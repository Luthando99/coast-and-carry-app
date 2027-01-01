namespace CoastCarry.Api.Domain;

public sealed record RequestBooking(string CollectionWindow);
public sealed record BookingDecision(string DecisionStatus);

// Project only the public route and agreed amount. Quote ownership stays on move_quotes.
public sealed record Booking(
    long Number, long QuoteNumber, string From, string To, int Amount, DateOnly CollectionDate,
    string CollectionWindow, string Status, DateTimeOffset RequestedAt, DateTimeOffset? DecidedAt)
{
    public string Id => $"BK-{Number}";
    public string QuoteId => $"CC-{QuoteNumber}";
}

public static class CollectionWindows
{
    // All routes are in South Africa (UTC+02:00). A window closes at its start.
    public static bool IsOpen(DateOnly date, string window, DateTimeOffset now)
    {
        var start = window switch
        {
            "Morning" => new TimeOnly(8, 0),
            "Afternoon" => new TimeOnly(13, 0),
            _ => throw new ArgumentOutOfRangeException(nameof(window))
        };
        return now < new DateTimeOffset(date.ToDateTime(start), TimeSpan.FromHours(2));
    }
}
