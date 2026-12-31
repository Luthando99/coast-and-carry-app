using System.Security.Cryptography;
using System.Text.Json;
using Npgsql;

namespace CoastCarry.Api;

// Only for development on a single computer. The bootstrap login is never persisted.
public static class LocalSetup
{
    public const string Database = "coast_carry_m2_dev";
    public const string Login = "coast_carry_m2_app";
    private sealed record Credentials(int Port, string Password);

    public static string Stage { get; private set; } = "Preparing local setup";

    public static string Password()
    {
        Stage = "Reading the hidden password";
        var password = ReadHidden();
        if (password.Length == 0)
            throw new InvalidOperationException("No password was received. Run again and type the postgres password at the hidden prompt before pressing Enter.");
        return password;
    }

    private static string ReadHidden()
    {
        Console.Write("PostgreSQL password (hidden, for setup only): ");
        if (Console.IsInputRedirected)
            return Console.ReadLine() ?? string.Empty;
        var value = new System.Text.StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(true);
            if (key.Key == ConsoleKey.Enter) break;
            if (key.Key == ConsoleKey.Backspace && value.Length > 0) value.Length--;
            else if (!char.IsControl(key.KeyChar)) value.Append(key.KeyChar);
        }
        Console.WriteLine();
        return value.ToString();
    }

    public static string Connection(int port, string database, string login, string password) =>
        new NpgsqlConnectionStringBuilder
        {
            Host = "127.0.0.1",
            Port = port,
            Username = login,
            Database = database,
            Password = password,
            Timeout = 5,
            CommandTimeout = 12,
            ApplicationName = "CoastCarryLocal",
            Pooling = database != "postgres",
            IncludeErrorDetail = false
        }.ConnectionString;

    public static int Port => int.Parse(Environment.GetEnvironmentVariable("COAST_PG_PORT") ?? "5432");

    // Use the same driver, connection settings and catalogue query in both modes.
    private static async Task<bool> CheckNames(NpgsqlConnection c)
    {
        await c.OpenAsync();
        Stage = "Checking database and role names";
        await using var check = new NpgsqlCommand("""
            SELECT EXISTS (SELECT FROM pg_database WHERE datname = 'coast_carry_m2_dev'),
                   EXISTS (SELECT FROM pg_roles WHERE rolname = 'coast_carry_m2_app')
            """, c);
        await using var reader = await check.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) throw new InvalidOperationException("The catalogue check returned no result.");
        var databaseExists = reader.GetBoolean(0);
        var roleExists = reader.GetBoolean(1);
        Console.WriteLine($"PostgreSQL login OK. Database exists = {databaseExists}. Role exists = {roleExists}.");
        return databaseExists || roleExists;
    }

    public static async Task Diagnose()
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(root)) throw new InvalidOperationException("User profile unavailable.");
        var fileExists = File.Exists(Path.Combine(root, "CoastCarry", "local-m2.json"));
        Console.WriteLine($"Read-only database check on 127.0.0.1:{Port}. Settings file exists = {fileExists}.");
        Console.WriteLine("Enter the local postgres account password. No characters will appear.");
        var admin = Connection(Port, "postgres", "postgres", Password());
        Stage = "Connecting as postgres";
        await using var c = new NpgsqlConnection(admin);
        bool namesUsed = await CheckNames(c);
        Console.WriteLine(!namesUsed && !fileExists
            ? "CHECK PASSED. Ready for first setup. Run Start.cmd."
            : "Login worked. Existing Coast & Carry items detected. No changes made.");
    }

    public static async Task<string> Configure()
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.Create);
        if (string.IsNullOrWhiteSpace(root)) throw new InvalidOperationException("User profile unavailable.");
        var dir = Path.Combine(root, "CoastCarry");
        var file = Path.Combine(dir, "local-m2.json");
        if (File.Exists(file))
        {
            Stage = "Reading local settings";
            var saved = JsonSerializer.Deserialize<Credentials>(await File.ReadAllTextAsync(file))
                ?? throw new InvalidOperationException("Local settings could not be read.");
            return Connection(saved.Port, Database, Login, saved.Password);
        }

        Console.WriteLine($"First run on 127.0.0.1:{Port}. Setup creates only the new {Database} database and {Login} role.");
        Console.WriteLine("Type the local postgres password. No characters will appear. Press Ctrl+C to cancel.");
        var admin = Connection(Port, "postgres", "postgres", Password());
        Stage = "Connecting as postgres";
        await using var c = new NpgsqlConnection(admin);
        if (await CheckNames(c))
            throw new InvalidOperationException("Existing Coast & Carry database or role found. No changes made. See README.");
        Stage = "Preparing local settings";
        Directory.CreateDirectory(dir);
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        // Hex is generated internally. No user input is interpolated into role or database DDL.
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await using var role = new NpgsqlCommand(
            $"CREATE ROLE coast_carry_m2_app LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE PASSWORD '{password}'", c);
        await using var create = new NpgsqlCommand("CREATE DATABASE coast_carry_m2_dev OWNER coast_carry_m2_app", c);
        await using var restrict = new NpgsqlCommand("REVOKE ALL ON DATABASE coast_carry_m2_dev FROM PUBLIC", c);
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        await using var settings = new FileStream(file, options);
        try
        {
            Stage = "Creating coast_carry_m2_app";
            await role.ExecuteNonQueryAsync();
        }
        catch
        {
            await settings.DisposeAsync();
            File.Delete(file);
            throw;
        }
        Stage = "Saving local settings";
        await JsonSerializer.SerializeAsync(settings, new Credentials(Port, password));
        await settings.FlushAsync();
        Stage = "Creating coast_carry_m2_dev";
        await create.ExecuteNonQueryAsync();
        Stage = "Restricting access to coast_carry_m2_dev";
        await restrict.ExecuteNonQueryAsync();
        return Connection(Port, Database, Login, password);
    }
}
