using System.Security.Cryptography;

namespace CoastCarry.Api;

// Only a selector is exposed to JavaScript. Different tabs can use separate accounts
// in the same browser. The corresponding secret travels in an HttpOnly cookie.
public sealed class TabSessions(TimeProvider clock)
{
    private sealed record Entry(SessionUser User, byte[] Secret);
    private readonly Dictionary<string, Entry> _sessions = new();
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(8);
    private static string Cookie(string selector) => "cc-m2-" + selector;
    private static CookieOptions Options(HttpRequest request) => new()
    {
        Path = "/api",
        HttpOnly = true,
        SameSite = SameSiteMode.Strict,
        Secure = request.IsHttps,
        MaxAge = Lifetime
    };

    public SignInResult Begin(HttpContext context, Actor actor)
    {
        var key = Guid.NewGuid().ToString("N");
        var secret = RandomNumberGenerator.GetBytes(32);
        var now = clock.GetUtcNow();
        var user = new SessionUser(actor.Id, actor.DisplayName, actor.Email, actor.IsMover, now + Lifetime);
        lock (_sessions)
        {
            foreach (var item in _sessions.Where(p => p.Value.User.Expires <= now).ToArray())
                _sessions.Remove(item.Key);
            _sessions.Add(key, new(user, secret));
        }
        context.Response.Cookies.Append(Cookie(key), Convert.ToHexString(secret), Options(context.Request));
        return new(key, user);
    }

    public SessionUser? Identify(HttpRequest request)
    {
        var key = request.Headers["X-Coast-Session"].ToString();
        if (!Guid.TryParseExact(key, "N", out _) ||
            request.Cookies[Cookie(key)] is not { Length: 64 } code) return null;
        Span<byte> bytes = stackalloc byte[32];
        if (Convert.FromHexString(code, bytes, out _, out _) != System.Buffers.OperationStatus.Done)
            return null;
        lock (_sessions)
        {
            if (!_sessions.TryGetValue(key, out var entry)) return null;
            if (clock.GetUtcNow() >= entry.User.Expires)
            {
                _sessions.Remove(key);
                return null;
            }
            if (!CryptographicOperations.FixedTimeEquals(entry.Secret, bytes)) return null;
            return entry.User;
        }
    }

    public void End(HttpContext context)
    {
        // The API gate has already verified this selector and its cookie.
        var key = context.Request.Headers["X-Coast-Session"].ToString();
        lock (_sessions) _sessions.Remove(key);
        context.Response.Cookies.Delete(Cookie(key), Options(context.Request));
    }
}
