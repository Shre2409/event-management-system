using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Components;

public record ErrorDto(string? Error);
public record LoginRes(string Token, string Role);
public record EventDto(int Id, string Title, string Date, string Venue, int Capacity, int SeatsLeft);
public record MyBooking(int Id, int EventId, string Status, string Title);
public record PerEventDto(string Title, int Capacity, int SeatsLeft, int Booked);
public record ReportDto(int TotalEvents, int ConfirmedBookings, int CancelledBookings, List<PerEventDto> PerEvent);

// C# client used by the Blazor UI to call the JWT-secured API
public class ApiClient
{
    private readonly HttpClient _http;
    public string? Token { get; private set; }
    public string? Role { get; private set; }
    public string? Email { get; private set; }
    public bool LoggedIn => Token != null;

    public ApiClient(NavigationManager nav)
    {
        _http = new HttpClient { BaseAddress = new Uri(nav.BaseUri) };
    }

    public async Task<(T? Data, string? Error)> Call<T>(HttpMethod method, string url, object? body = null)
    {
        var req = new HttpRequestMessage(method, url);
        if (Token != null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        if (body != null) req.Content = JsonContent.Create(body);
        var res = await _http.SendAsync(req);
        if (res.IsSuccessStatusCode) return (await res.Content.ReadFromJsonAsync<T>(), null);

        var msg = "Not allowed";
        try
        {
            var e = await res.Content.ReadFromJsonAsync<ErrorDto>();
            if (!string.IsNullOrEmpty(e?.Error)) msg = e.Error;
        }
        catch { }
        return (default, msg);
    }

    public async Task<string?> Login(string email, string password)
    {
        var (r, err) = await Call<LoginRes>(HttpMethod.Post, "api/login", new AuthReq(email, password));
        if (err != null) return err;
        Token = r!.Token; Role = r.Role; Email = email;
        return null;
    }

    public async Task<string?> Register(string email, string password)
    {
        var (_, err) = await Call<object>(HttpMethod.Post, "api/register", new AuthReq(email, password));
        return err;
    }

    public void Logout() { Token = null; Role = null; Email = null; }
}
