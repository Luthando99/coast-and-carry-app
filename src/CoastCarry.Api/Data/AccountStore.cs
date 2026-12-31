using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Npgsql;

namespace CoastCarry.Api.Data;

public sealed class AccountStore(NpgsqlDataSource db)
{
    private static readonly PasswordHasher<Actor> Hasher = new(
        Options.Create(new PasswordHasherOptions { IterationCount = 220_000 }));
    private static readonly Actor Missing = new(Guid.Empty, "", "", false);
    private readonly string _dummyHash = Hasher.HashPassword(Missing, Guid.NewGuid().ToString());

    public async Task<bool> HasMover(CancellationToken ct)
    {
        await using var command = db.CreateCommand("SELECT EXISTS(SELECT FROM public.accounts WHERE is_mover)");
        return await command.ExecuteScalarAsync(ct) is true;
    }

    public async Task<Actor?> Register(string displayName, string email, string password, bool mover, CancellationToken ct)
    {
        var actor = new Actor(Guid.NewGuid(), displayName, email, mover);
        await using var cmd = db.CreateCommand("""
            INSERT INTO public.accounts (id, display_name, email, password_hash, is_mover)
            VALUES (@id, @name, @email, @hash, @mover)
            ON CONFLICT DO NOTHING
            """);
        cmd.Parameters.AddWithValue("id", actor.Id);
        cmd.Parameters.AddWithValue("name", actor.DisplayName);
        cmd.Parameters.AddWithValue("email", actor.Email);
        cmd.Parameters.AddWithValue("hash", Hasher.HashPassword(actor, password));
        cmd.Parameters.AddWithValue("mover", mover);
        return await cmd.ExecuteNonQueryAsync(ct) == 1 ? actor : null;
    }

    public async Task<Actor?> Authenticate(string email, string password, CancellationToken ct)
    {
        Actor? actor = null;
        string hash = _dummyHash;
        await using (var cmd = db.CreateCommand("""
            SELECT id, display_name, is_mover, password_hash FROM public.accounts WHERE email = @email
            """))
        {
            cmd.Parameters.AddWithValue("email", email);
            await using var row = await cmd.ExecuteReaderAsync(ct);
            if (await row.ReadAsync(ct))
            {
                actor = new(row.GetGuid(0), row.GetString(1), email, row.GetBoolean(2));
                hash = row.GetString(3);
            }
        }
        // Unknown addresses take the same password verification path.
        var result = Hasher.VerifyHashedPassword(actor ?? Missing, hash, password);
        return result == PasswordVerificationResult.Failed ? null : actor;
    }
}
