using System.Net;
using System.Net.Http.Json;
using CoastCarry.Api.Domain;
using static CheckHttp;

internal static class BookingChecks
{
    private static async Task<bool> Windows(HttpClient client, string quote, string morning, string afternoon)
    {
        var result = await client.GetFromJsonAsync<Dictionary<string, string>>(quote + "/collection-windows");
        return result is { Count: 2 } && result["morning"] == morning && result["afternoon"] == afternoon;
    }

    public static async Task<Booking> Run(HttpClient sam, HttpClient jamie, HttpClient mover, HttpClient anonymous,
        Move move, ManualClock clock, Action<bool, string> check)
    {
        const string list = "/api/bookings";
        const string original = "/api/quotes/1001";
        const string request = original + "/booking";
        var morning = new RequestBooking("Morning");
        var afternoon = new RequestBooking("Afternoon");
        var confirm = new BookingDecision("Confirmed");
        var reject = new BookingDecision("Rejected");

        check(await Get(anonymous, list) == 401 && await Post(anonymous, request, morning) == 401,
            "Booking reads and submissions require sign-in");
        check((await mover.GetFromJsonAsync<Booking[]>(list))!.Length == 0,
            "Existing accepted quotes do not reserve slots or create bookings");
        check(await Post(mover, request, morning) == 403, "Mover cannot request bookings on behalf of customers");
        check(await Post(jamie, request, morning) == 404 && await Post(sam, "/api/quotes/0/booking", morning) == 404,
            "Unowned and unknown quotes are unavailable for booking");
        check(await Post(sam, request, new { }) == 400 && await Post(sam, request, new RequestBooking("Night")) == 400,
            "A supported collection window is required");
        check(await Post(sam, request, new { collectionWindow = "Morning", amount = 1 }) == 400 &&
            await Post(sam, request, new { collectionWindow = "Morning", collectionDate = move.Date.AddDays(1) }) == 400 &&
            await Post(sam, request, new { collectionWindow = "Morning", status = "Confirmed" }) == 400,
            "Cannot supply booking price, date or status");
        var declined = await NewQuote(jamie, move);
        const string windows = original + "/collection-windows";
        check(await Get(anonymous, windows) == 401 && await Get(mover, windows) == 403,
            "Collection windows require a customer session");
        check(await Get(jamie, windows) == 404 && await Get(sam, "/api/quotes/0/collection-windows") == 404,
            "Availability hides other customers' quotes and unknown references");
        check(await Get(jamie, declined + "/collection-windows") == 409,
            "Availability requires an accepted quote");
        check(await Post(jamie, declined + "/booking", morning) == 409, "Requested quote cannot be booked");
        check(await Post(mover, declined + "/offer", new Offer(4000)) == 200 &&
            await Post(jamie, declined + "/booking", morning) == 409, "Unanswered offer cannot be booked");
        check(await Post(jamie, declined + "/decision", new Decision("Declined")) == 200 &&
            await Post(jamie, declined + "/booking", morning) == 409, "Declined quote cannot be booked");

        using var created = await sam.PostAsJsonAsync(request, morning);
        var first = (await created.Content.ReadFromJsonAsync<Booking>())!;
        var detail = created.Headers.Location!.OriginalString;
        check(created.StatusCode == HttpStatusCode.Created && detail == $"{list}/{first.Number}" &&
            first.Id == "BK-1001" && first.QuoteId == "CC-1001" && first.Status == "Pending" &&
            first.RequestedAt == clock.GetUtcNow() && first.DecidedAt is null,
            "First booking has its own reference, location and pending status");
        check(first.Amount == 3800 && first.CollectionDate == move.Date && first.CollectionWindow == "Morning" &&
            first.From == move.From && first.To == move.To, "The booking uses the agreed R3 800, route and date");
        var json = await created.Content.ReadAsStringAsync();
        check(!json.Contains("estimate", StringComparison.OrdinalIgnoreCase) && !json.Contains(move.Phone) &&
            !json.Contains(move.Email), "Booking summary omits internal estimates and contact details");
        check(await Get(jamie, detail) == 404 && (await jamie.GetFromJsonAsync<Booking[]>(list))!.Length == 0 &&
            await Post(jamie, request, morning) == 404, "Other customer cannot see or replay the booking");
        check(await Get(anonymous, detail) == 401 && await Post(anonymous, detail + "/decision", confirm) == 401,
            "Anonymous booking details and decisions are blocked");
        check(await Post(sam, detail + "/decision", confirm) == 403 &&
            await Post(jamie, detail + "/decision", reject) == 403, "Only the mover can decide");
        check(await Post(mover, detail + "/decision", new BookingDecision("Accepted")) == 400 &&
            await Post(mover, list + "/0/decision", confirm) == 404, "Invalid and missing booking decisions refused");
        check(await Post(sam, request, morning) == 200 && await Post(sam, request, afternoon) == 409 &&
            (await sam.GetFromJsonAsync<Booking[]>(list))!.Single() == first, "Retries cannot change the collection window");

        var competing = await Accepted(jamie, mover, move);
        check(await Windows(jamie, competing[..^"/booking".Length], "Open", "Open"),
            "A pending booking leaves both windows open without revealing booking details");
        var retries = await Task.WhenAll(Post(jamie, competing, morning), Post(jamie, competing, morning));
        var second = (await jamie.GetFromJsonAsync<Booking[]>(list))!.Single();
        check(retries.Order().SequenceEqual(new[] { 200, 201 }) && second.Number != first.Number,
            "Simultaneous retries produce one pending booking");
        check((await mover.GetFromJsonAsync<Booking[]>(list))!.SequenceEqual(new[] { second, first }) &&
            (await sam.GetFromJsonAsync<Booking[]>(list))!.Single() == first && await Get(sam, $"{list}/{second.Number}") == 404,
            "Mover sees both pending requests and each customer sees only their own");

        var otherDetail = $"{list}/{second.Number}";
        var race = await Task.WhenAll(Post(mover, detail + "/decision", confirm),
                                      Post(mover, otherDetail + "/decision", confirm));
        check(race.Order().SequenceEqual(new[] { 200, 409 }), "One crew cannot confirm two bookings for one slot");
        var won = race[0] == 200;
        var loser = won ? otherDetail : detail;
        var winner = won ? detail : otherDetail;
        var saved = (await mover.GetFromJsonAsync<Booking>(winner))!;
        check(saved.Status == "Confirmed" && saved.DecidedAt == clock.GetUtcNow() &&
            (await mover.GetFromJsonAsync<Booking>(loser))!.Status == "Pending",
            "The winning slot persists and the losing request remains pending");
        check(await Post(mover, winner + "/decision", reject) == 409 &&
            await Post(mover, loser + "/decision", confirm) == 409, "Final decisions and occupied slots are protected");
        check(await Post(mover, loser + "/decision", reject) == 200 &&
            (await (won ? jamie : sam).GetFromJsonAsync<Booking>(loser))!.Status == "Rejected" &&
            await Post(mover, loser + "/decision", confirm) == 409, "The losing customer sees a final rejection");
        check((await sam.GetFromJsonAsync<Quote>(original))!.Status == "Accepted" &&
            (await jamie.GetFromJsonAsync<Quote>($"/api/quotes/{second.QuoteNumber}"))!.Status == "Accepted",
            "Neither booking decision changes the associated quote");
        var alternate = await Accepted(sam, mover, move);
        check(await Windows(sam, alternate[..^"/booking".Length], "Taken", "Open"),
            "Only the confirmed window shows as taken");
        check(await Post(sam, alternate, morning) == 409, "A new request for a confirmed slot is refused");
        using var alternative = await sam.PostAsJsonAsync(alternate, afternoon);
        var afternoonPath = alternative.Headers.Location!.OriginalString;
        check(alternative.StatusCode == HttpStatusCode.Created, "A different window on the same day stays open");
        check(await Post(mover, afternoonPath + "/decision", reject) == 200,
            "The mover can reject an unconfirmed request without taking the slot");
        var replacement = await Accepted(jamie, mover, move);
        using var later = await jamie.PostAsJsonAsync(replacement, afternoon);
        check(later.StatusCode == HttpStatusCode.Created &&
            await Post(mover, later.Headers.Location!.OriginalString + "/decision", confirm) == 200,
            "Afternoon can be confirmed alongside a morning booking after an earlier rejection");

        var tomorrow = await Accepted(jamie, mover, move with { Date = move.Date.AddDays(1) });
        using var nextDay = await jamie.PostAsJsonAsync(tomorrow, morning);
        var nextPath = nextDay.Headers.Location!.OriginalString;
        check(nextDay.StatusCode == HttpStatusCode.Created, "The same window on another date stays open");
        var answers = await Task.WhenAll(Post(mover, nextPath + "/decision", confirm),
                                         Post(mover, nextPath + "/decision", reject));
        check(answers.Order().SequenceEqual(new[] { 200, 409 }) &&
            (await jamie.GetFromJsonAsync<Booking>(nextPath))!.Status == (answers[0] == 200 ? "Confirmed" : "Rejected"),
            "Only one concurrent decision on the same booking succeeds");

        var changing = await Accepted(sam, mover, move with { Date = move.Date.AddDays(2) });
        var conflicting = await Task.WhenAll(Post(sam, changing, morning), Post(sam, changing, afternoon));
        check(conflicting.Order().SequenceEqual(new[] { 201, 409 }),
            "Competing windows on the same quote create only one booking");

        clock.Advance(TimeSpan.FromMinutes(1));
        check(!CollectionWindows.IsOpen(move.Date, "Morning", clock.GetUtcNow()) &&
            CollectionWindows.IsOpen(move.Date, "Afternoon", clock.GetUtcNow()),
            "08:00 SAST closes the morning window only");
        using var firstRetry = await sam.PostAsJsonAsync(request, morning);
        using var secondRetry = await jamie.PostAsJsonAsync(competing, morning);
        check(firstRetry.StatusCode == HttpStatusCode.OK && secondRetry.StatusCode == HttpStatusCode.OK &&
            (await firstRetry.Content.ReadFromJsonAsync<Booking>())!.Status == (won ? "Confirmed" : "Rejected") &&
            (await secondRetry.Content.ReadFromJsonAsync<Booking>())!.Status == (won ? "Rejected" : "Confirmed") &&
            (await mover.GetFromJsonAsync<Booking[]>(list))!.Length == 6,
            "Identical retries after cutoff preserve both decisions without duplicates");
        return saved;
    }

    public static async Task Cutoff(HttpClient sam, HttpClient mover, Move move, ManualClock clock,
        Action<bool, string> check)
    {
        // A new day, with no reservations. An occupied slot must not mask a cutoff failure.
        move = move with { Date = Rates.LocalDate(clock.GetUtcNow()) };
        var morning = new RequestBooking("Morning");
        var afternoon = new RequestBooking("Afternoon");
        var confirm = new BookingDecision("Confirmed");
        var late = await Accepted(sam, mover, move);
        using var before = await sam.PostAsJsonAsync(await Accepted(sam, mover, move), morning);
        var action = before.Headers.Location!.OriginalString + "/decision";
        clock.Advance(TimeSpan.FromMinutes(1));
        var quote = late[..^"/booking".Length];
        check(await Windows(sam, quote, "Closed", "Open"), "Picker closes morning at 08:00 SAST");
        check(await Post(sam, late, morning) == 409 && await Post(mover, action, confirm) == 409,
            "With no reservation, 08:00 SAST still blocks both requests and confirmation");
        check(await Post(mover, action, new BookingDecision("Rejected")) == 200,
            "An expired request can still be rejected");
        using var later = await sam.PostAsJsonAsync(await Accepted(sam, mover, move), afternoon);
        check(later.StatusCode == HttpStatusCode.Created, "A later window can still be requested");
        clock.Advance(TimeSpan.FromHours(5));
        check(await Windows(sam, quote, "Closed", "Closed"), "Picker closes both windows at 13:00 SAST");
        check(await Post(sam, late, afternoon) == 409 &&
            await Post(mover, later.Headers.Location!.OriginalString + "/decision", confirm) == 409,
            "At 13:00 SAST a new afternoon request and a late confirmation are refused");
    }

    private static async Task<string> NewQuote(HttpClient client, Move move)
    {
        var quote = new RequestQuote(Guid.NewGuid(), move);
        using var result = await client.PostAsJsonAsync("/api/quotes", quote);
        result.EnsureSuccessStatusCode();
        return result.Headers.Location!.OriginalString;
    }

    private static async Task<string> Accepted(HttpClient client, HttpClient mover, Move move)
    {
        var path = await NewQuote(client, move);
        using var offer = await mover.PostAsJsonAsync(path + "/offer", new Offer(4100));
        offer.EnsureSuccessStatusCode();
        using var decision = await client.PostAsJsonAsync(path + "/decision", new Decision("Accepted"));
        decision.EnsureSuccessStatusCode();
        return path + "/booking";
    }
}
