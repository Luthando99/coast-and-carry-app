using System.Net.Http.Headers;
using System.Net.Http.Json;
using CoastCarry.Api;
using CoastCarry.Api.Domain;
using Microsoft.AspNetCore.Builder;
using Npgsql;

// The tests run a real Kestrel server and exercise the same static files as the app.
var apiRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../src/CoastCarry.Api"));
if (!File.Exists(Path.Combine(apiRoot, "wwwroot", "index.html")))
    throw new InvalidOperationException("Run the checks in the unpacked source tree.");
Directory.SetCurrentDirectory(apiRoot);
var credentials = new NpgsqlConnectionStringBuilder(await LocalSetup.Configure());
var name = "coast_carry_check_" + Guid.NewGuid().ToString("N");
Console.WriteLine("Creating an isolated test database. Nothing is inserted in coast_carry_dev.");
await using var admin = new NpgsqlConnection(LocalSetup.Connection(credentials.Port, "postgres",
    "postgres", LocalSetup.Password()));
await admin.OpenAsync();
await using var create = new NpgsqlCommand($"CREATE DATABASE {name} OWNER coast_carry_app", admin);
await create.ExecuteNonQueryAsync();
credentials.Database = name;
int checks = 0;
try
{
    var access = new LocalAccess();
    var example = new Move("Durban", "Johannesburg", "Berea", "Melville", Rates.Today.AddDays(14),
        "3 flights of stairs", "Ground floor", "Third floor. No lift.", new() { ["sofa"] = 1, ["box"] = 4 },
        [], "Sam Demo", "000 000 0000", "sam@example.com");
    var request = new RequestQuote(Guid.NewGuid(), example);
    const string quotes = "/api/quotes";
    const string me = "/api/me";
    string path;
    await using (var app = await QuoteApi.Create(credentials.ConnectionString, access, 0))
    {
        await app.StartAsync();
        using var anonymous = Client(app, null);
        using var a = Client(app, access.For("Customer A"));
        using var b = Client(app, access.For("Customer B"));
        using var mover = Client(app, access.For("Mover"));
        Check((await anonymous.GetStringAsync("/health")).Contains("ready"), "Health reads PostgreSQL");
        Check((await anonymous.GetStringAsync("/")).Contains("Coast &amp; Carry"), "App serves the quote form");
        Check(await Get(anonymous, quotes) == 401, "Requests require a valid code");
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
        await app.StopAsync();
    }
    var rotated = new LocalAccess();
    await using (var restarted = await QuoteApi.Create(credentials.ConnectionString, rotated, 0))
    {
        await restarted.StartAsync();
        using var stale = Client(restarted, access.For("Customer A"));
        using var a = Client(restarted, rotated.For("Customer A"));
        Check(await Get(stale, me) == 401, "Old access code expires after restart");
        var q = (await a.GetFromJsonAsync<Quote>(path))!;
        Check(q.Status == "Accepted" && q.Offer?.Amount == 3800 && q.QuotedAt.HasValue && q.DecidedAt.HasValue,
            "Final decision and quote survive API restart");
        await restarted.StopAsync();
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
static HttpClient Client(WebApplication app, string? code)
{
    var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
    if (code != null) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", code);
    return client;
}
static async Task<int> Get(HttpClient client, string url)
{
    using var result = await client.GetAsync(url);
    return (int)result.StatusCode;
}
static async Task<int> Post(HttpClient client, string url, object input)
{
    using var result = await client.PostAsJsonAsync(url, input);
    return (int)result.StatusCode;
}
