using System.Text.Json;
using CoastCarry.Api.Domain;
using Npgsql;
using NpgsqlTypes;

namespace CoastCarry.Api.Data;

public sealed class QuoteStore(NpgsqlDataSource db)
{
    public async Task Migrate(CancellationToken ct)
    {
        await using var connection = await db.OpenConnectionAsync(ct);
        await using var tx = await connection.BeginTransactionAsync(ct);
        await using var command = connection.CreateCommand();
        command.Transaction = tx;
        command.CommandText = """
            SELECT pg_advisory_xact_lock(1836200410);
            CREATE TABLE IF NOT EXISTS public.cc_schema (version integer PRIMARY KEY);
            """;
        await command.ExecuteNonQueryAsync(ct);
        command.CommandText = "SELECT COALESCE(max(version),0) FROM public.cc_schema";
        int version = (int)(await command.ExecuteScalarAsync(ct))!;
        if (version != 0 && version != 2) throw new InvalidOperationException("Only a separate M2 database is supported.");
        if (version == 0)
        {
            command.CommandText = await Script("002_accounts.sql", ct) + "\nINSERT INTO public.cc_schema VALUES (2);";
            await command.ExecuteNonQueryAsync(ct);
        }
        // Keep v2 readers compatible. The booking extension only adds new objects.
        command.CommandText = await Script("003_bookings.sql", ct);
        await command.ExecuteNonQueryAsync(ct);
        await tx.CommitAsync(ct);
    }

    private static async Task<string> Script(string name, CancellationToken ct)
    {
        using var stream = typeof(QuoteStore).Assembly.GetManifestResourceStream(
            $"CoastCarry.Api.Data.{name}") ?? throw new InvalidOperationException("Missing migration.");
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync(ct);
    }

    private const string Columns = """
        number, move, status, created_at, quoted_at, decided_at,
        estimated_route, estimated_load, estimated_stairs, estimated_extras, amount, comment
        """;

    private static Quote Read(NpgsqlDataReader r, bool mover)
    {
        var move = JsonSerializer.Deserialize<Move>(r.GetString(1), JsonSerializerOptions.Web)!;
        return new(r.GetInt64(0), move, r.GetString(2), r.GetFieldValue<DateTimeOffset>(3),
            r.IsDBNull(4) ? null : r.GetFieldValue<DateTimeOffset>(4),
            r.IsDBNull(5) ? null : r.GetFieldValue<DateTimeOffset>(5),
            mover ? new Estimate(r.GetInt32(6), r.GetInt32(7), r.GetInt32(8), r.GetInt32(9)) : null,
            r.IsDBNull(10) ? null : new Offer(r.GetInt32(10), r.GetString(11)));
    }

    public async Task<List<Quote>> Find(Actor actor, long? number, CancellationToken ct)
    {
        var sql = $"SELECT {Columns} FROM public.move_quotes WHERE (@all OR customer=@customer)";
        if (number.HasValue) sql += " AND number=@number";
        await using var cmd = db.CreateCommand(sql + " ORDER BY number DESC");
        cmd.Parameters.AddWithValue("all", actor.IsMover);
        cmd.Parameters.AddWithValue("customer", actor.Id);
        if (number.HasValue) cmd.Parameters.AddWithValue("number", number.Value);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var result = new List<Quote>();
        while (await reader.ReadAsync(ct)) result.Add(Read(reader, actor.IsMover));
        return result;
    }

    public async Task<(Quote? Value, bool Created)> Submit(Actor actor, RequestQuote request, CancellationToken ct)
    {
        var q = Rates.Calculate(request.Move);
        string json = JsonSerializer.Serialize(request.Move, JsonSerializerOptions.Web);
        await using var insert = db.CreateCommand($"""
            INSERT INTO public.move_quotes
              (customer,request_id,move,estimated_route,estimated_load,estimated_stairs,estimated_extras)
            VALUES (@customer,@id,@move,@route,@load,@stairs,@extras)
            ON CONFLICT (customer,request_id) DO NOTHING RETURNING {Columns}
            """);
        insert.Parameters.AddWithValue("customer", actor.Id);
        insert.Parameters.AddWithValue("id", request.RequestId);
        insert.Parameters.AddWithValue("move", NpgsqlDbType.Jsonb, json);
        insert.Parameters.AddWithValue("route", q.Route);
        insert.Parameters.AddWithValue("load", q.Load);
        insert.Parameters.AddWithValue("stairs", q.Stairs);
        insert.Parameters.AddWithValue("extras", q.Add);
        await using (var reader = await insert.ExecuteReaderAsync(ct))
            if (await reader.ReadAsync(ct)) return (Read(reader, false), true);

        // A separate statement sees the committed row after a concurrent unique-key conflict.
        await using var existing = db.CreateCommand($"""
            SELECT {Columns} FROM public.move_quotes
            WHERE customer=@customer AND request_id=@id AND move=@move
            """);
        existing.Parameters.AddWithValue("customer", actor.Id);
        existing.Parameters.AddWithValue("id", request.RequestId);
        existing.Parameters.AddWithValue("move", NpgsqlDbType.Jsonb, json);
        await using var match = await existing.ExecuteReaderAsync(ct);
        return (await match.ReadAsync(ct) ? Read(match, false) : null, false);
    }

    public async Task<Quote?> MakeOffer(long number, Offer offer, CancellationToken ct)
    {
        await using var cmd = db.CreateCommand($"""
            UPDATE public.move_quotes SET status='Quoted', amount=@amount, comment=@comment, quoted_at=now()
            WHERE number=@number AND status='Requested' RETURNING {Columns}
            """);
        cmd.Parameters.AddWithValue("number", number);
        cmd.Parameters.AddWithValue("amount", offer.Amount);
        cmd.Parameters.AddWithValue("comment", offer.Comment.Trim());
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? Read(reader, true) : null;
    }

    public async Task<Quote?> Decide(Actor actor, long number, Decision decision, CancellationToken ct)
    {
        // State and ownership are checked by the same statement that finalises the quote.
        await using var cmd = db.CreateCommand($"""
            UPDATE public.move_quotes SET status=@decision, decided_at=now()
            WHERE number=@number AND customer=@customer AND status='Quoted' RETURNING {Columns}
            """);
        cmd.Parameters.AddWithValue("number", number);
        cmd.Parameters.AddWithValue("customer", actor.Id);
        cmd.Parameters.AddWithValue("decision", decision.DecisionStatus);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? Read(reader, false) : null;
    }

    public async Task<bool> Ready(CancellationToken ct)
    {
        await using var cmd = db.CreateCommand("""
            SELECT version FROM public.cc_schema WHERE version = 2
                AND to_regclass('public.move_bookings') IS NOT NULL
                AND to_regclass('public.one_confirmed_collection') IS NOT NULL
            """);
        return await cmd.ExecuteScalarAsync(ct) is 2;
    }
}
