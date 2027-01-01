using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using CoastCarry.Api;
using CoastCarry.Api.Domain;
using Microsoft.AspNetCore.Builder;
using Npgsql;
using static CheckHttp;

// The tests run a real Kestrel server and exercise the same static files as the app.
if (args is not ([] or ["--browser"]))
    throw new ArgumentException("Use --browser for Chromium or omit it for the API checks.");
var apiRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../src/CoastCarry.Api"));
if (!File.Exists(Path.Combine(apiRoot, "wwwroot", "index.html")))
    throw new InvalidOperationException("Run the checks in the unpacked source tree.");
Directory.SetCurrentDirectory(apiRoot);
var credentials = new NpgsqlConnectionStringBuilder(await LocalSetup.Configure());
var name = "coast_carry_check_" + Guid.NewGuid().ToString("N");
Console.WriteLine("Creating an isolated test database. Nothing is inserted in coast_carry_m2_dev.");
await using var admin = new NpgsqlConnection(LocalSetup.Connection(credentials.Port, "postgres",
    "postgres", LocalSetup.Password()));
await admin.OpenAsync();
await using var create = new NpgsqlCommand($"CREATE DATABASE {name} OWNER coast_carry_m2_app", admin);
await create.ExecuteNonQueryAsync();
credentials.Database = name;
int checks = 0;
try
{
    var access = new MoverSetup();
    if (args is ["--browser"])
    {
        // Launch a separate Kestrel instance on a random port, never the local demo.
        await using var browserApp = await QuoteApi.Create(credentials.ConnectionString, access, 0);
        await browserApp.StartAsync();
        var script = Path.Combine(apiRoot, "../../tests/CoastCarry.Checks/browser.cjs");
        var options = new ProcessStartInfo("node")
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            ArgumentList = { script, browserApp.Urls.Single() }
        };
        using var node = Process.Start(options) ?? throw new InvalidOperationException("Could not start Node.js.");
        await node.StandardInput.WriteLineAsync(access.Invitation);
        node.StandardInput.Close();
        await node.WaitForExitAsync();
        await browserApp.StopAsync();
        if (node.ExitCode != 0) throw new Exception("Browser regression checks failed.");
        return;
    }
    var clock = new ManualClock();
    string password = Convert.ToHexString(RandomNumberGenerator.GetBytes(20));
    var customerA = new Registration("Customer A", "A@example.com", password);
    var customerB = new Registration("Customer B", "b@example.com", password);
    var desk = new Registration("Mover", "desk@example.com", password, access.Invitation);
    var cookies = new CookieContainer();
    string oldSession;
    const string register = "/api/auth/register";
    const string login = "/api/auth/login";
    const string logout = "/api/auth/logout";
    var example = new Move("Durban", "Johannesburg", "Berea", "Melville", Rates.Today.AddDays(14),
        "3 flights of stairs", "Ground floor", "Third floor. No lift.", new() { ["sofa"] = 1, ["box"] = 4 },
        [], "Sam Demo", "000 000 0000", "sam@example.com");
    var request = new RequestQuote(Guid.NewGuid(), example);
    const string quotes = "/api/quotes";
    const string me = "/api/me";
    string path;
    await using (var app = await QuoteApi.Create(credentials.ConnectionString, access, 0, clock))
    {
        await app.StartAsync();
        using var anonymous = Client(app);
        using var a = Client(app, cookies);
        using var b = Client(app, cookies);
        using var mover = Client(app, cookies);
        Check((await anonymous.GetStringAsync("/api/auth/setup")) == """{"needsMover":true}""",
            "Fresh setup offers mover enrolment");
        Check(await Post(anonymous, register, customerA with { Password = "short" }) == 400, "Short password rejected");
        Check(await Post(anonymous, register, customerA with { Email = "invalid" }) == 400, "Invalid email rejected");
        Check(await Post(anonymous, register, new { customerA.DisplayName, customerA.Email, password, isMover = true }) == 400,
            "Registration does not take a role");
        Check(await Post(anonymous, register, desk with { Invitation = "wrong" }) == 403,
            "A mover needs the invitation");
        using (var crossOrigin = Client(app))
        {
            crossOrigin.DefaultRequestHeaders.Add("Origin", "https://example.invalid");
            Check(await Post(crossOrigin, register, customerA) == 403, "Different origin refused");
        }
        using (var ordinaryForm = Client(app))
        {
            ordinaryForm.DefaultRequestHeaders.Remove("X-Coast-Client");
            Check(await Post(ordinaryForm, register, customerA) == 403, "API requires the application header");
        }
        oldSession = await Enter(a, register, customerA, false);
        Check(await Post(anonymous, register, customerA with { Email = " a@EXAMPLE.com " }) == 409,
            "Email uniqueness ignores case and outer spaces");
        await Enter(b, register, customerB, false);
        await Enter(mover, register, desk, true);
        Check((await anonymous.GetStringAsync("/api/auth/setup")) == """{"needsMover":false}""",
            "Mover setup closes after registration");
        Check(await Post(anonymous, register, desk with { Email = "second@example.com" }) == 409,
            "One enrolment only for the mover desk");
        Check(await Post(anonymous, login, new Credentials(customerA.Email, password + "x")) == 401,
            "Incorrect password denied");
        Check(await Post(anonymous, login, new Credentials("unknown@example.com", password)) == 401,
            "Unknown email denied");
        using (var alone = Client(app))
        {
            alone.DefaultRequestHeaders.Add("X-Coast-Session", oldSession);
            Check(await Get(alone, me) == 401, "Selector alone is not a session");
        }
        using (var missing = Client(app, cookies))
            Check(await Get(missing, me) == 401, "Tabs require a selector as well as cookies");
        await using (var connection = new NpgsqlConnection(credentials.ConnectionString))
        {
            await connection.OpenAsync();
            await using var db = new NpgsqlCommand("""
                SELECT count(*) = 3 AND count(DISTINCT password_hash) = 3
                    AND bool_and(password_hash <> @password) AND count(*) FILTER (WHERE is_mover) = 1
                FROM public.accounts
                """, connection);
            db.Parameters.AddWithValue("password", password);
            Check(await db.ExecuteScalarAsync() is true, "Unique password hashes and one mover in PostgreSQL");
        }
        Check((await anonymous.GetStringAsync("/health")).Contains("ready"), "Health reads PostgreSQL");
        Check((await anonymous.GetStringAsync("/")).Contains("Coast &amp; Carry"), "App serves the quote form");
        Check(await Get(anonymous, quotes) == 401, "Requests require a valid session");
        Check((await b.GetStringAsync(me)).Contains("Customer B"), "Identity comes from the server");
        Check(await Post(mover, quotes, request) == 403, "A mover cannot submit as a customer");
        Check(await Post(a, quotes, new { request.RequestId, request.Move, amount = 1 }) == 400, "Client-supplied price rejected");
        Check(await Post(a, quotes, request with { Move = example with { Date = Rates.Today.AddDays(-1) } }) == 400, "Past date rejected");
        Check(await Post(a, quotes, request with { Move = example with { Qty = new() } }) == 400, "Empty inventory rejected");
        Check(await Post(a, quotes, request with { Move = example with { Qty = new() { ["box"] = 100 } } }) == 400, "Quantity bounded");
        Check(await Post(a, quotes, request with { Move = example with { Qty = new() { ["other"] = 1 }, Notes = " " } }) == 400, "Other items require notes");
        Check(await Post(a, quotes, request with { Move = example with { Extras = ["packing", "packing"] } }) == 400, "Duplicate extras rejected");
        Check(await Post(a, quotes, request with { Move = example with { Phone = "12" } }) == 400, "Malformed phone rejected");
        Check(await Post(a, quotes, request with { Move = example with { Qty = null! } }) == 400, "Null inventory rejected");
        Check(await Post(a, quotes, request with { Move = example with { Pickup = "Melville", From = "Johannesburg" } }) == 400, "Duplicate endpoints rejected");
        Check(await Post(a, quotes, request with { Move = example with { To = "Atlantis" } }) == 400, "Unknown city rejected");

        using var submitted = await a.PostAsJsonAsync(quotes, request);
        var created = (await submitted.Content.ReadFromJsonAsync<Quote>())!;
        path = submitted.Headers.Location!.OriginalString;
        Check((int)submitted.StatusCode == 201 && created.Status == "Requested" && created.Id == "CC-1001", "New quote and reference");
        Check(created.Estimate is null && created.Offer is null, "Internal estimate stays on the mover side");
        Check(await Post(a, quotes, request) == 200 && (await a.GetFromJsonAsync<Quote[]>(quotes))!.Length == 1, "Identical retry reuses request");
        Check(await Post(a, quotes, request with { Move = example with { Notes = "Changed" } }) == 409, "Reusing the ID with different details conflicts");
        Check(await Get(b, path) == 404 && (await b.GetFromJsonAsync<Quote[]>(quotes))!.Length == 0, "Another customer cannot read the quote");
        Check(await Post(a, path + "/offer", new Offer(123)) == 403, "A customer cannot offer a price");
        Check(await Post(a, path + "/decision", new Decision("Accepted")) == 409, "Cannot decide before pricing");
        var inspected = (await mover.GetFromJsonAsync<Quote>(path))!;
        Check(inspected.Move.Qty["box"] == 4 && inspected.Move.Stairs == example.Stairs, "Inventory and access survive the round trip");
        Check(inspected.Estimate == new Estimate(2800, 440, 450, 0) && inspected.Estimate.Total == 3690, "Sample suggestion is R3 690");
        Check(await Post(mover, path + "/offer", new Offer(0)) == 400, "Price must be positive");
        Check(await Post(mover, path + "/offer", new { amount = 1.5 }) == 400, "No fractions of a rand");
        var offer = new Offer(3800, "Protective wrapping included");
        Check(await Post(mover, path + "/offer", offer) == 200, "Mover may adjust to R3 800");
        Check(await Post(mover, path + "/offer", new Offer(4700)) == 409, "Offer cannot be silently replaced");
        Check((await a.GetFromJsonAsync<Quote>(path))!.Offer == offer, "Customer receives final amount and note");
        Check(await Post(mover, path + "/decision", new Decision("Accepted")) == 403, "Mover cannot answer");
        Check(await Post(b, path + "/decision", new Decision("Accepted")) == 404, "Other customer cannot decide");
        Check(await Post(a, path + "/decision", new Decision("Maybe")) == 400, "Unknown decision rejected");
        Check(await Post(a, path + "/decision", new Decision("Accepted")) == 200, "Customer can accept");
        Check(await Post(a, path + "/decision", new Decision("Declined")) == 409, "Final decision cannot be reversed");

        var other = request with { RequestId = Guid.NewGuid(), Move = example with { Stairs = "Lift available", Notes = "", Extras = ["packing", "assembly"] } };
        var submittedTogether = await Task.WhenAll(Post(b, quotes, other), Post(b, quotes, other));
        Check(submittedTogether.Order().SequenceEqual(new[] { 200, 201 }), "Simultaneous retries create only one quote");
        var second = (await b.GetFromJsonAsync<Quote[]>(quotes))!.Single();
        var secondPath = $"{quotes}/{second.Number}";
        Check((await mover.GetFromJsonAsync<Quote>(secondPath))!.Estimate?.Total == 4090, "Lift, packing and assembly priced correctly");
        var offers = await Task.WhenAll(Post(mover, secondPath + "/offer", new Offer(3700)),
                                        Post(mover, secondPath + "/offer", new Offer(3900)));
        Check(offers.Order().SequenceEqual(new[] { 200, 409 }), "Exactly one concurrent offer wins");
        var decisions = await Task.WhenAll(Post(b, secondPath + "/decision", new Decision("Accepted")),
                                           Post(b, secondPath + "/decision", new Decision("Declined")));
        var final = (await mover.GetFromJsonAsync<Quote>(secondPath))!;
        Check(decisions.Order().SequenceEqual(new[] { 200, 409 }) &&
              final.Status == (decisions[0] == 200 ? "Accepted" : "Declined") && final.DecidedAt.HasValue,
              "Concurrent accept and decline persist only the winning decision");
        using var third = await b.PostAsJsonAsync(quotes, request with { RequestId = Guid.NewGuid() });
        var thirdPath = third.Headers.Location!.OriginalString;
        Check(await Post(mover, thirdPath + "/offer", new Offer(3450)) == 200 &&
              await Post(b, thirdPath + "/decision", new Decision("Declined")) == 200 &&
              (await mover.GetFromJsonAsync<Quote>(thirdPath))!.Status == "Declined", "Decline visible to mover");
        using (var otherSession = Client(app))
        {
            await Enter(otherSession, login, new Credentials("a@EXAMPLE.COM", password), false);
            var original = (await otherSession.GetFromJsonAsync<Actor>(me))!;
            Check(original.Id == (await a.GetFromJsonAsync<Actor>(me))!.Id &&
                await Get(otherSession, path) == 200, "Re-login restores the same owner");
            Check(await Post(otherSession, logout, new { }) == 200 && await Get(otherSession, me) == 401,
                "Logout clears the session");
            Check(await Get(a, me) == 200 && await Get(mover, me) == 200, "Signing out leaves other sessions usable");
        }
        // Copy the cookie before logout to check server-side invalidation independently.
        using (var past = Client(app))
        {
            var session = b.DefaultRequestHeaders.GetValues("X-Coast-Session").Single();
            past.DefaultRequestHeaders.Add("X-Coast-Session", session);
            past.DefaultRequestHeaders.Add("Cookie", cookies.GetCookieHeader(new Uri(b.BaseAddress!, me)));
            Check(await Get(past, me) == 200 && await Post(b, logout, new { }) == 200 &&
                await Get(past, me) == 401, "Logout revokes the session on the server");
        }
        await app.StopAsync();
    }
    var rotated = new MoverSetup();
    await using (var restarted = await QuoteApi.Create(credentials.ConnectionString, rotated, 0, clock))
    {
        await restarted.StartAsync();
        using var stale = Client(restarted, cookies);
        stale.DefaultRequestHeaders.Add("X-Coast-Session", oldSession);
        Check((await stale.GetStringAsync("/api/auth/setup")) == """{"needsMover":false}""", "Mover setup remains closed after restart");
        Check(await Get(stale, me) == 401, "Old session expires after restart");
        using var a = Client(restarted);
        await Enter(a, login, new Credentials(customerA.Email, password), false);
        using var returningMover = Client(restarted);
        await Enter(returningMover, login, new Credentials(desk.Email, password), true);
        Check(await Get(returningMover, path) == 200, "Mover role survives restart");
        Check(await Post(stale, register, desk with { Email = "extra@example.com", Invitation = rotated.Invitation }) == 409,
            "Restart cannot create a second mover");
        var q = (await a.GetFromJsonAsync<Quote>(path))!;
        Check(q.Status == "Accepted" && q.Offer?.Amount == 3800 && q.QuotedAt.HasValue && q.DecidedAt.HasValue,
            "Final decision and quote survive API restart");
        // PostgreSQL length(text) counts code points. A supplementary letter uses two UTF-16 units.
        using var names = Client(restarted);
        var sample = customerA with { Email = "names@example.com" };
        var invalidNames = new[]
        {
            (" 𐐀 ", "One supplementary letter"),
            ("💜", "One emoji"),
            (new string('A', 48) + "𐐀", "A name longer than 48 code points")
        };
        foreach (var (displayName, reason) in invalidNames)
        {
            using var rejected = await names.PostAsJsonAsync(register, sample with { DisplayName = displayName });
            Check(rejected.StatusCode == HttpStatusCode.BadRequest &&
                (await rejected.Content.ReadAsStringAsync()).Contains("Enter a name between 2 and 48 characters.") &&
                !rejected.Headers.Contains("Set-Cookie"), $"{reason} returns 400 without a session");
        }
        foreach (var length in new[] { 2, 48 })
        {
            var valid = string.Concat(Enumerable.Repeat("𐐀", length));
            using var accepted = await names.PostAsJsonAsync(register, sample with
            {
                DisplayName = $" {valid} ", Email = $"user{length}@example.com"
            });
            Check(accepted.StatusCode == HttpStatusCode.Created &&
                (await accepted.Content.ReadFromJsonAsync<SignedIn>())!.User.DisplayName == valid,
                $"Name with {length} supplementary letters registers intact after trimming");
        }
        clock.Advance(TimeSpan.FromHours(8));
        Check(await Get(a, me) == 401 && await Get(returningMover, path) == 401, "Eight-hour session limit");
        int status = 0;
        for (var i = 0; i < 21 && status != 429; i++)
            status = await Post(stale, login, new Credentials(null, null));
        Check(status == 429, "Account requests are rate limited");
        await restarted.StopAsync();
    }

    // Reuse the original accepted CC-1001 on collection day, just before 08:00 SAST.
    var beforePickup = new DateTimeOffset(example.Date.ToDateTime(new TimeOnly(7, 59)), TimeSpan.FromHours(2));
    clock.Advance(beforePickup - clock.GetUtcNow());
    Booking confirmed;
    await using (var bookingApp = await QuoteApi.Create(credentials.ConnectionString, new MoverSetup(), 0, clock))
    {
        await bookingApp.StartAsync();
        using var a = Client(bookingApp);
        using var b = Client(bookingApp);
        using var mover = Client(bookingApp);
        using var anonymous = Client(bookingApp);
        await Enter(a, login, new Credentials(customerA.Email, password), false);
        await Enter(b, login, new Credentials(customerB.Email, password), false);
        await Enter(mover, login, new Credentials(desk.Email, password), true);
        confirmed = await BookingChecks.Run(a, b, mover, anonymous, example, clock, Check);
        await bookingApp.StopAsync();
    }
    clock.Advance(beforePickup.AddDays(3) - clock.GetUtcNow());
    await using (var reopened = await QuoteApi.Create(credentials.ConnectionString, new MoverSetup(), 0, clock))
    {
        await reopened.StartAsync();
        using var mover = Client(reopened);
        await Enter(mover, login, new Credentials(desk.Email, password), true);
        Check(await mover.GetFromJsonAsync<Booking>($"/api/bookings/{confirmed.Number}") == confirmed,
            "Confirmed booking, agreed price and timestamps survive restart");
        using var a = Client(reopened);
        await Enter(a, login, new Credentials(customerA.Email, password), false);
        await BookingChecks.Cutoff(a, mover, example, clock, Check);
        await reopened.StopAsync();
    }
}
finally
{
    NpgsqlConnection.ClearAllPools();
    await using var cleanup = new NpgsqlCommand($"DROP DATABASE {name}", admin);
    await cleanup.ExecuteNonQueryAsync();
    Console.WriteLine("Removed the temporary test database.");
}
Console.WriteLine($"{checks} checks passed.");

void Check(bool passed, string label)
{
    if (!passed) throw new Exception("FAIL " + label);
    Console.WriteLine($"PASS {++checks:00}  {label}");
}
static HttpClient Client(WebApplication app, CookieContainer? cookies = null)
{
    var handler = new HttpClientHandler { CookieContainer = cookies ?? new CookieContainer() };
    var client = new HttpClient(handler) { BaseAddress = new Uri(app.Urls.Single()) };
    client.DefaultRequestHeaders.Add("X-Coast-Client", "web");
    return client;
}
async Task<string> Enter(HttpClient client, string url, object input, bool mover)
{
    using var response = await client.PostAsJsonAsync(url, input);
    response.EnsureSuccessStatusCode();
    var body = (await response.Content.ReadFromJsonAsync<SignedIn>())!;
    var cookie = response.Headers.GetValues("Set-Cookie").Single();
    Check(body.User.IsMover == mover && body.Session.Length == 32 &&
          cookie.Contains("httponly", StringComparison.OrdinalIgnoreCase) &&
          cookie.Contains("samesite=strict", StringComparison.OrdinalIgnoreCase),
          $"{url} returns the expected role and protected cookie");
    client.DefaultRequestHeaders.Add("X-Coast-Session", body.Session);
    return body.Session;
}
sealed record SignedIn(Actor User, string Session);
sealed class ManualClock : TimeProvider
{
    private DateTimeOffset _now = DateTimeOffset.UtcNow;
    public override DateTimeOffset GetUtcNow() => _now;
    public void Advance(TimeSpan amount) => _now += amount;
}
