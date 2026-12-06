using System.Security.Claims;
using EventManagement.Components;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

var secret = builder.Configuration["JWT_SECRET"] ?? "dev-only-secret-change-me-please-32-bytes-min!!";
var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
// On Azure App Service (Linux) /home is persistent, so the database survives restarts.
var dbFile = Environment.GetEnvironmentVariable("WEBSITE_SITE_NAME") != null ? "/home/events.db" : "events.db";

builder.Services.AddDbContext<AppDb>(o => o.UseSqlite($"Data Source={dbFile}"));
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            IssuerSigningKey = key,
            ValidateIssuer = false,
            ValidateAudience = false,
            RoleClaimType = "role",
            NameClaimType = "email"
        };
    });
builder.Services.AddAuthorization();
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddScoped<ApiClient>();

var app = builder.Build();

// Create the database and seed demo users on first run
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDb>();
    db.Database.EnsureCreated();
    if (!db.Users.Any())
    {
        db.Users.AddRange(
            new User { Email = "admin@x.com", PasswordHash = BCrypt.Net.BCrypt.HashPassword("admin123"), Role = "admin" },
            new User { Email = "org@x.com", PasswordHash = BCrypt.Net.BCrypt.HashPassword("org123"), Role = "organiser" });
        db.SaveChanges();
    }
}

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();
app.MapStaticAssets();

// ---------- helpers ----------
string MakeToken(User u) => new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
{
    Claims = new Dictionary<string, object> { ["sub"] = u.Id.ToString(), ["email"] = u.Email, ["role"] = u.Role },
    Expires = DateTime.UtcNow.AddHours(8),
    SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256)
});

static int UserId(ClaimsPrincipal u) =>
    int.Parse(u.FindFirst("sub")?.Value ?? u.FindFirst(ClaimTypes.NameIdentifier)!.Value);

static IResult Err(int code, string msg) => Results.Json(new { error = msg }, statusCode: code);

static bool CanManage(ClaimsPrincipal u, Event e) => u.IsInRole("admin") || e.CreatedBy == UserId(u);

var api = app.MapGroup("/api");

// ---------- Auth ----------
api.MapPost("/register", async (AuthReq r, AppDb db) =>
{
    if (string.IsNullOrWhiteSpace(r.Email) || string.IsNullOrWhiteSpace(r.Password))
        return Err(400, "Email and password required");
    var email = r.Email.Trim().ToLower();
    if (await db.Users.AnyAsync(u => u.Email == email)) return Err(400, "Email already registered");
    db.Users.Add(new User { Email = email, PasswordHash = BCrypt.Net.BCrypt.HashPassword(r.Password), Role = "participant" });
    await db.SaveChangesAsync();
    return Results.Ok(new { ok = true });
});

api.MapPost("/login", async (AuthReq r, AppDb db) =>
{
    var email = (r.Email ?? "").Trim().ToLower();
    var u = await db.Users.FirstOrDefaultAsync(x => x.Email == email);
    if (u is null || !BCrypt.Net.BCrypt.Verify(r.Password ?? "", u.PasswordHash))
        return Err(401, "Invalid credentials");
    return Results.Ok(new { token = MakeToken(u), role = u.Role });
});

api.MapPatch("/users/{id:int}/role", async (int id, RoleReq r, AppDb db) =>
{
    if (r.Role is not ("admin" or "organiser" or "participant")) return Err(400, "Invalid role");
    var u = await db.Users.FindAsync(id);
    if (u is null) return Err(404, "User not found");
    u.Role = r.Role;
    await db.SaveChangesAsync();
    return Results.Ok(new { u.Id, u.Email, u.Role });
}).RequireAuthorization(p => p.RequireRole("admin"));

api.MapGet("/users", async (AppDb db) =>
    await db.Users.Select(u => new { u.Id, u.Email, u.Role }).ToListAsync())
    .RequireAuthorization(p => p.RequireRole("admin"));

// ---------- Events ----------
api.MapGet("/events", async (AppDb db) =>
    await db.Events.Where(e => e.Status == "published").OrderBy(e => e.Date).ToListAsync());

api.MapPost("/events", async (EventReq r, ClaimsPrincipal u, AppDb db) =>
{
    if (string.IsNullOrWhiteSpace(r.Title) || r.Capacity <= 0) return Err(400, "Title and a capacity above 0 are required");
    var e = new Event
    {
        Title = r.Title, Date = r.Date, Venue = r.Venue,
        Capacity = r.Capacity, SeatsLeft = r.Capacity, Status = "draft", CreatedBy = UserId(u)
    };
    db.Events.Add(e);
    await db.SaveChangesAsync();
    return Results.Ok(e);
}).RequireAuthorization(p => p.RequireRole("admin", "organiser"));

api.MapPut("/events/{id:int}", async (int id, EventUpdate r, ClaimsPrincipal u, AppDb db) =>
{
    var e = await db.Events.FindAsync(id);
    if (e is null) return Err(404, "Event not found");
    if (!CanManage(u, e)) return Err(403, "You can only edit your own events");
    e.Title = r.Title ?? e.Title;
    e.Date = r.Date ?? e.Date;
    e.Venue = r.Venue ?? e.Venue;
    await db.SaveChangesAsync();
    return Results.Ok(e);
}).RequireAuthorization(p => p.RequireRole("admin", "organiser"));

api.MapPatch("/events/{id:int}/publish", async (int id, ClaimsPrincipal u, AppDb db) =>
{
    var e = await db.Events.FindAsync(id);
    if (e is null) return Err(404, "Event not found");
    if (!CanManage(u, e)) return Err(403, "You can only publish your own events");
    e.Status = "published";
    await db.SaveChangesAsync();
    return Results.Ok(e);
}).RequireAuthorization(p => p.RequireRole("admin", "organiser"));

api.MapDelete("/events/{id:int}", async (int id, ClaimsPrincipal u, AppDb db) =>
{
    var e = await db.Events.FindAsync(id);
    if (e is null) return Err(404, "Event not found");
    if (!CanManage(u, e)) return Err(403, "You can only delete your own events");
    db.Bookings.RemoveRange(db.Bookings.Where(b => b.EventId == id));
    db.Events.Remove(e);
    await db.SaveChangesAsync();
    return Results.Ok(new { ok = true });
}).RequireAuthorization(p => p.RequireRole("admin", "organiser"));

// ---------- Bookings ----------
api.MapPost("/events/{id:int}/book", async (int id, ClaimsPrincipal u, AppDb db) =>
{
    var uid = UserId(u);
    var e = await db.Events.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.Status == "published");
    if (e is null) return Err(404, "Event not found");
    if (await db.Bookings.AnyAsync(b => b.EventId == id && b.UserId == uid && b.Status == "confirmed"))
        return Err(400, "Already booked");

    // Atomic capacity control: only decrement if a seat is still available
    var took = await db.Events.Where(x => x.Id == id && x.SeatsLeft > 0)
        .ExecuteUpdateAsync(s => s.SetProperty(x => x.SeatsLeft, x => x.SeatsLeft - 1));
    if (took == 0) return Err(400, "Event is full");

    var bk = new Booking { EventId = id, UserId = uid, Status = "confirmed", At = DateTime.UtcNow };
    db.Bookings.Add(bk);
    await db.SaveChangesAsync();
    return Results.Ok(bk);
}).RequireAuthorization(p => p.RequireRole("participant"));

api.MapPost("/bookings/{id:int}/cancel", async (int id, ClaimsPrincipal u, AppDb db) =>
{
    var uid = UserId(u);
    var b = await db.Bookings.FirstOrDefaultAsync(x => x.Id == id && x.UserId == uid);
    if (b is null || b.Status == "cancelled") return Err(400, "Cannot cancel this booking");
    b.Status = "cancelled";
    await db.SaveChangesAsync();
    await db.Events.Where(x => x.Id == b.EventId)
        .ExecuteUpdateAsync(s => s.SetProperty(x => x.SeatsLeft, x => x.SeatsLeft + 1));
    return Results.Ok(b);
}).RequireAuthorization(p => p.RequireRole("participant"));

api.MapGet("/bookings/me", async (ClaimsPrincipal u, AppDb db) =>
{
    var uid = UserId(u);
    var list = await (from b in db.Bookings
                      where b.UserId == uid
                      join e in db.Events on b.EventId equals e.Id
                      orderby b.At descending
                      select new { b.Id, b.EventId, b.Status, b.At, title = e.Title }).ToListAsync();
    return Results.Ok(list);
}).RequireAuthorization();

// ---------- Report ----------
api.MapGet("/report", async (ClaimsPrincipal u, AppDb db) =>
{
    var uid = UserId(u);
    var events = u.IsInRole("admin") ? db.Events : db.Events.Where(e => e.CreatedBy == uid);
    var ids = await events.Select(e => e.Id).ToListAsync();
    var perEvent = await events.Select(e => new
    {
        e.Title, e.Capacity, e.SeatsLeft,
        Booked = db.Bookings.Count(b => b.EventId == e.Id && b.Status == "confirmed")
    }).ToListAsync();
    return Results.Ok(new
    {
        totalEvents = ids.Count,
        confirmedBookings = await db.Bookings.CountAsync(b => ids.Contains(b.EventId) && b.Status == "confirmed"),
        cancelledBookings = await db.Bookings.CountAsync(b => ids.Contains(b.EventId) && b.Status == "cancelled"),
        perEvent
    });
}).RequireAuthorization(p => p.RequireRole("admin", "organiser"));

app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.Run();
