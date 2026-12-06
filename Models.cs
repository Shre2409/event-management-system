using Microsoft.EntityFrameworkCore;

public class User
{
    public int Id { get; set; }
    public string Email { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string Role { get; set; } = "participant"; // admin | organiser | participant
}

public class Event
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string Date { get; set; } = "";
    public string Venue { get; set; } = "";
    public int Capacity { get; set; }
    public int SeatsLeft { get; set; }
    public string Status { get; set; } = "draft"; // draft | published
    public int CreatedBy { get; set; }
}

public class Booking
{
    public int Id { get; set; }
    public int EventId { get; set; }
    public int UserId { get; set; }
    public string Status { get; set; } = "confirmed"; // confirmed | cancelled
    public DateTime At { get; set; } = DateTime.UtcNow;
}

public class AppDb(DbContextOptions<AppDb> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Event> Events => Set<Event>();
    public DbSet<Booking> Bookings => Set<Booking>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<User>().HasIndex(u => u.Email).IsUnique();
    }
}

public record AuthReq(string Email, string Password);
public record EventReq(string Title, string Date, string Venue, int Capacity);
public record EventUpdate(string? Title, string? Date, string? Venue);
public record RoleReq(string Role);
