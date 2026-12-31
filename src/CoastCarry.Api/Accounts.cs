using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using CoastCarry.Api.Data;

namespace CoastCarry.Api;

public sealed record Actor(Guid Id, string DisplayName, string Email, bool IsMover);
public sealed record SessionUser(Guid Id, string DisplayName, string Email, bool IsMover, DateTimeOffset Expires)
{
    public Actor AsActor() => new(Id, DisplayName, Email, IsMover);
}
public sealed record SignInResult(string Session, SessionUser User);
public sealed record Registration(string? DisplayName, string? Email, string? Password, string? Invitation = null);
public sealed record Credentials(string? Email, string? Password);
public sealed class PublicAccountAction;

public sealed class MoverSetup
{
    // A fresh invitation is issued locally until the single desk has an owner.
    public string Invitation { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
    public bool Allows(string code) => code.Length == Invitation.Length &&
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(Invitation), Encoding.UTF8.GetBytes(code));
}

public static class Accounts
{
    public static void MapAccountEndpoints(this WebApplication app)
    {
        var open = app.MapGroup("/api/auth").WithMetadata(new PublicAccountAction());
        open.MapGet("/setup", async (AccountStore store, CancellationToken ct) =>
            Results.Ok(new { needsMover = !await store.HasMover(ct) }));
        open.MapPost("/register", Register).RequireRateLimiting("accounts");
        open.MapPost("/login", Login).RequireRateLimiting("accounts");
        app.MapPost("/api/auth/logout", (HttpContext context, TabSessions sessions) =>
        {
            sessions.End(context);
            return Results.Ok(new { signedOut = true });
        });
    }

    private static string? Address(string? raw)
    {
        var email = raw?.Trim().ToLowerInvariant();
        if (email is not { Length: >= 3 and <= 254 } || email.Any(c => c <= 32 || c >= 127) ||
            !MailAddress.TryCreate(email, out var address) || address.Address != email ||
            !address.Host.Contains('.') || address.Host.EndsWith('.')) return null;
        return email;
    }

    private static async Task<IResult> Register(Registration input, HttpContext context, AccountStore store,
        MoverSetup mover, TabSessions sessions, CancellationToken ct)
    {
        var name = input.DisplayName?.Trim();
        // Match PostgreSQL length(text), including letters outside the BMP.
        if (name is null || name.EnumerateRunes().Count() is < 2 or > 48 || name.Any(char.IsControl))
            return Results.Problem(statusCode: 400, title: "Enter a name between 2 and 48 characters.");
        if (Address(input.Email) is not { } email)
            return Results.Problem(statusCode: 400, title: "Enter a valid email address.");
        if (input.Password is not { Length: >= 12 and <= 128 } password || string.IsNullOrWhiteSpace(password))
            return Results.Problem(statusCode: 400, title: "Use a password with 12 to 128 characters.");
        bool invited = input.Invitation is not null;
        if (invited && !mover.Allows(input.Invitation!.Trim()))
            return Results.Problem(statusCode: 403, title: "Check the current mover invitation in the terminal.");
        var user = await store.Register(name, email, password, invited, ct);
        if (user is null)
            return Results.Problem(statusCode: 409, title: "Account unavailable. Try signing in or use another email.");
        return Results.Json(sessions.Begin(context, user), statusCode: 201);
    }

    private static async Task<IResult> Login(Credentials input, HttpContext context, AccountStore store,
        TabSessions sessions, CancellationToken ct)
    {
        if (Address(input.Email) is not { } email || input.Password is not { Length: >= 1 and <= 128 } password ||
            await store.Authenticate(email, password, ct) is not { } user)
            return Results.Problem(statusCode: 401, title: "Check your email address and password.");
        return Results.Ok(sessions.Begin(context, user));
    }
}
