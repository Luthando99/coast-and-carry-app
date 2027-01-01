using CoastCarry.Api.Domain;
using Npgsql;

namespace CoastCarry.Api.Data;

public sealed class BookingStore(NpgsqlDataSource db)
{
    private const string Columns = """
        b.number, b.quote_number, q.move->>'from', q.move->>'to', q.amount,
        b.collection_date, b.collection_window, b.status, b.requested_at, b.decided_at
        """;

    private static Booking Read(NpgsqlDataReader r) => new(
        r.GetInt64(0), r.GetInt64(1), r.GetString(2), r.GetString(3), r.GetInt32(4),
        r.GetFieldValue<DateOnly>(5), r.GetString(6), r.GetString(7),
        r.GetFieldValue<DateTimeOffset>(8), r.IsDBNull(9) ? null : r.GetFieldValue<DateTimeOffset>(9));

    public async Task<List<Booking>> Find(Actor actor, long? number, CancellationToken ct)
    {
        var sql = $"""
            SELECT {Columns} FROM public.move_bookings b
            JOIN public.move_quotes q ON q.number=b.quote_number
            WHERE (@desk OR q.customer=@customer)
            """;
        if (number.HasValue) sql += " AND b.number=@number";
        await using var cmd = db.CreateCommand(sql + " ORDER BY b.number DESC");
        cmd.Parameters.AddWithValue("desk", actor.IsMover);
        cmd.Parameters.AddWithValue("customer", actor.Id);
        if (number.HasValue) cmd.Parameters.AddWithValue("number", number.Value);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var bookings = new List<Booking>();
        while (await reader.ReadAsync(ct)) bookings.Add(Read(reader));
        return bookings;
    }

    public async Task<HashSet<string>> ConfirmedWindows(DateOnly date, CancellationToken ct)
    {
        await using var cmd = db.CreateCommand("""
            SELECT collection_window FROM public.move_bookings
            WHERE collection_date=@date AND status='Confirmed'
            """);
        cmd.Parameters.AddWithValue("date", date);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var windows = new HashSet<string>();
        while (await reader.ReadAsync(ct)) windows.Add(reader.GetString(0));
        return windows;
    }

    public async Task<(Booking? Value, bool Created)> Request(
        Actor owner, Quote quote, string window, DateTimeOffset now, CancellationToken ct)
    {
        // The quote and its date are immutable after acceptance. Skip the insert for
        // expired windows, but still return the original booking for an identical retry.
        bool created = false;
        if (CollectionWindows.IsOpen(quote.Move.Date, window, now))
        {
            await using var cmd = db.CreateCommand("""
                INSERT INTO public.move_bookings (quote_number, collection_date, collection_window, requested_at)
                SELECT number, @date, @window, @now FROM public.move_quotes
                WHERE number=@quote AND customer=@owner AND status='Accepted'
                  AND NOT EXISTS (
                    SELECT FROM public.move_bookings
                    WHERE collection_date=@date AND collection_window=@window AND status='Confirmed'
                  )
                ON CONFLICT (quote_number) DO NOTHING
                """);
            cmd.Parameters.AddWithValue("quote", quote.Number);
            cmd.Parameters.AddWithValue("owner", owner.Id);
            cmd.Parameters.AddWithValue("date", quote.Move.Date);
            cmd.Parameters.AddWithValue("window", window);
            cmd.Parameters.AddWithValue("now", now);
            created = await cmd.ExecuteNonQueryAsync(ct) == 1;
        }

        // A new statement sees a competing insert once the unique-key wait finishes.
        await using var existing = db.CreateCommand($"""
            SELECT {Columns} FROM public.move_bookings b JOIN public.move_quotes q ON q.number=b.quote_number
            WHERE b.quote_number=@quote AND q.customer=@owner
            """);
        existing.Parameters.AddWithValue("quote", quote.Number);
        existing.Parameters.AddWithValue("owner", owner.Id);
        await using var reader = await existing.ExecuteReaderAsync(ct);
        return (await reader.ReadAsync(ct) ? Read(reader) : null, created);
    }

    public async Task<Booking?> Decide(long number, string status, DateTimeOffset now, CancellationToken ct)
    {
        await using var cmd = db.CreateCommand($"""
            UPDATE public.move_bookings b SET status=@status, decided_at=@now
            FROM public.move_quotes q
            WHERE b.number=@number AND b.status='Pending' AND q.number=b.quote_number
            RETURNING {Columns}
            """);
        cmd.Parameters.AddWithValue("number", number);
        cmd.Parameters.AddWithValue("status", status);
        cmd.Parameters.AddWithValue("now", now);
        try
        {
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            return await reader.ReadAsync(ct) ? Read(reader) : null;
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation &&
                                            ex.ConstraintName == "one_confirmed_collection")
        {
            // The unique index also resolves races between different booking IDs.
            return null;
        }
    }
}
