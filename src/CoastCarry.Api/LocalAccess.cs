using System.Security.Cryptography;
using System.Text;

namespace CoastCarry.Api;

public sealed record Actor(string Id, bool IsMover);

public sealed class LocalAccess
{
    private readonly (Actor Person, string Code)[] _people =
    [
        (new("Customer A",false), Code()),
        (new("Customer B",false), Code()),
        (new("Mover",true), Code())
    ];

    private static string Code() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    public string For(string id) => _people.Single(p => p.Person.Id == id).Code;

    public Actor? Identify(string header)
    {
        if (!header.StartsWith("Bearer ", StringComparison.Ordinal) || header.Length != 39) return null;
        var candidate = Encoding.ASCII.GetBytes(header[7..]);
        foreach (var (person, code) in _people)
            if (CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(code), candidate)) return person;
        return null;
    }

    public void Show()
    {
        Console.WriteLine("\nCoast & Carry | LOCAL DEMO ONLY | http://127.0.0.1:5187");
        Console.WriteLine("Open two tabs. Paste one code per tab. Codes expire on restart. Keep them private.");
        foreach (var (person, code) in _people) Console.WriteLine($"{person.Id,-12} {code}");
        Console.WriteLine("Use fictional contact details. Ctrl+C stops the app.\n");
    }
}
