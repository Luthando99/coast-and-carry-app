using System.Text.RegularExpressions;

namespace CoastCarry.Api.Domain;

public sealed record Move(
    string From, string To, string Pickup, string Dropoff, DateOnly Date,
    string Stairs, string EndAccess, string Notes, Dictionary<string, int> Qty,
    string[] Extras, string Name, string Phone, string Email);

public sealed record RequestQuote(Guid RequestId, Move Move);
public sealed record Offer(int Amount, string Comment = "");
public sealed record Decision(string DecisionStatus);
public sealed record Estimate(int Route, int Load, int Stairs, int Add)
{
    public int Total => Route + Load + Stairs + Add;
}

public sealed record Quote(
    long Number, Move Move, string Status, DateTimeOffset CreatedAt,
    DateTimeOffset? QuotedAt, DateTimeOffset? DecidedAt, Estimate? Estimate, Offer? Offer)
{
    public string Id => $"CC-{Number}";
}

public static class Rates
{
    // Illustrative whole-rand prices. Always calculated here, never supplied by the client.
    private static readonly Dictionary<string, int> Load = new()
    {
        ["sofa"] = 300,
        ["chair"] = 130,
        ["box"] = 35,
        ["bed"] = 300,
        ["table"] = 150,
        ["fridge"] = 250,
        ["washer"] = 200,
        ["tv"] = 90,
        ["other"] = 100
    };
    private static readonly Dictionary<string, int> Flights = new()
    {
        ["Ground floor"] = 0,
        ["Lift available"] = 0,
        ["1 flight of stairs"] = 1,
        ["2 flights of stairs"] = 2,
        ["3 flights of stairs"] = 3,
        ["4+ flights of stairs"] = 4
    };
    private static readonly Dictionary<string, int> Extras = new() { ["packing"] = 500, ["assembly"] = 350 };
    private static readonly string[] Cities = ["Durban", "Johannesburg", "Cape Town"];

    public static DateOnly Today => LocalDate(DateTimeOffset.UtcNow);
    public static DateOnly LocalDate(DateTimeOffset now) => DateOnly.FromDateTime(now.UtcDateTime.AddHours(2));

    public static Estimate Calculate(Move m)
    {
        int route = (m.From, m.To) switch
        {
            ("Durban", "Johannesburg") or ("Johannesburg", "Durban") => 2800,
            ("Cape Town", "Durban") or ("Durban", "Cape Town") => 5400,
            ("Cape Town", "Johannesburg") or ("Johannesburg", "Cape Town") => 4600,
            _ when m.From == m.To => 650,
            _ => throw new ArgumentException("Unsupported route")
        };
        return new(route, m.Qty.Sum(x => x.Value * Load[x.Key]),
            150 * (Flights[m.Stairs] + Flights[m.EndAccess]), m.Extras.Sum(x => Extras[x]));
    }

    public static bool Text(string? value, int min, int max) =>
        value is not null && value.Length <= max && value.Trim().Length >= min && !value.Contains('\0');

    public static string? Validate(RequestQuote? request, DateOnly today)
    {
        if (request is null || request.RequestId == Guid.Empty || request.Move is not { } m)
            return "A request ID and move details are required.";
        if (!Cities.Contains(m.From) || !Cities.Contains(m.To) ||
            !Text(m.Pickup, 1, 70) || !Text(m.Dropoff, 1, 70))
            return "Choose supported cities and enter both suburbs.";
        if (m.From == m.To && m.Pickup.Trim().Equals(m.Dropoff.Trim(), StringComparison.OrdinalIgnoreCase))
            return "Choose two different suburbs for a local move.";
        if (m.Date < today || m.Date > today.AddDays(365))
            return "Choose a date within 365 days from today (South Africa).";
        if (m.Stairs is null || m.EndAccess is null ||
            !Flights.ContainsKey(m.Stairs) || !Flights.ContainsKey(m.EndAccess))
            return "Choose access at both addresses.";
        if (m.Qty is not { Count: > 0 } || m.Qty.Any(x => !Load.ContainsKey(x.Key) || x.Value is < 1 or > 99))
            return "Choose at least one listed item and enter 1 to 99 of each.";
        if (m.Extras is null || m.Extras.Any(x => x is null || !Extras.ContainsKey(x)) ||
            m.Extras.Distinct().Count() != m.Extras.Length)
            return "Choose each listed extra only once.";
        if (!Text(m.Notes, m.Qty.ContainsKey("other") ? 1 : 0, 500))
            return "Describe any unlisted items and limit notes to 500 characters.";
        if (!Text(m.Name, 2, 80) || !Text(m.Email, 3, 120) ||
            !Regex.IsMatch(m.Email.Trim(), @"^[^\s@]+@[^\s@]+\.[^\s@]+$"))
            return "Enter a sample name and email address.";
        if (!Text(m.Phone, 1, 20) ||
            !Regex.IsMatch(Regex.Replace(m.Phone, @"[\s()\-]", ""), @"^(0[0-9]{9}|\+27[0-9]{9})$"))
            return "Enter a sample 10-digit South African phone number or its +27 equivalent.";
        return null;
    }
}
