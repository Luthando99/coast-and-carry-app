using CoastCarry.Api.Data;
using CoastCarry.Api.Domain;

public static partial class QuoteApi
{
    private static void MapBookingEndpoints(WebApplication app)
    {
        app.MapGet("/api/quotes/{number:long}/collection-windows", async (long number, HttpContext c,
            QuoteStore quotes, BookingStore db, TimeProvider clock, CancellationToken ct) =>
        {
            var actor = Who(c);
            if (actor.IsMover) return Denied();
            var quote = (await quotes.Find(actor, number, ct)).SingleOrDefault();
            if (quote is null) return Absent();
            if (quote.Status != "Accepted") return Conflict("Accept the quote before choosing a collection window.");

            // A snapshot for the picker. The booking write still checks capacity and time.
            var date = quote.Move.Date;
            var taken = await db.ConfirmedWindows(date, ct);
            var now = clock.GetUtcNow();
            string Availability(string window) => !CollectionWindows.IsOpen(date, window, now)
                ? "Closed" : taken.Contains(window) ? "Taken" : "Open";
            return Results.Ok(new { morning = Availability("Morning"), afternoon = Availability("Afternoon") });
        });

        app.MapGet("/api/bookings", (HttpContext c, BookingStore db, CancellationToken ct) =>
            db.Find(Who(c), null, ct));

        app.MapGet("/api/bookings/{number:long}", async (long number, HttpContext c, BookingStore db, CancellationToken ct) =>
            (await db.Find(Who(c), number, ct)).SingleOrDefault() is { } b ? Results.Ok(b) : BookingAbsent());

        app.MapPost("/api/quotes/{number:long}/booking", async (long number, RequestBooking input,
            HttpContext c, QuoteStore quotes, BookingStore db, TimeProvider clock, CancellationToken ct) =>
        {
            var actor = Who(c);
            if (actor.IsMover) return Denied();
            if (input.CollectionWindow is not ("Morning" or "Afternoon"))
                return Invalid("Choose Morning or Afternoon.");
            var quote = (await quotes.Find(actor, number, ct)).SingleOrDefault();
            if (quote is null) return Absent();
            if (quote.Status != "Accepted") return Conflict("Accept the quote before requesting a booking.");

            var (booking, created) = await db.Request(actor, quote, input.CollectionWindow, clock.GetUtcNow(), ct);
            if (booking is null) return Conflict("This collection window has started or is already reserved.");
            if (booking.CollectionWindow != input.CollectionWindow)
                return Conflict("This quote already has a booking request for another window.");
            return created ? Results.Created($"/api/bookings/{booking.Number}", booking) : Results.Ok(booking);
        });

        app.MapPost("/api/bookings/{number:long}/decision", async (long number, BookingDecision input,
            HttpContext c, BookingStore db, TimeProvider clock, CancellationToken ct) =>
        {
            var actor = Who(c);
            if (!actor.IsMover) return Denied();
            if (input.DecisionStatus is not ("Confirmed" or "Rejected"))
                return Invalid("Choose Confirmed or Rejected.");
            var booking = (await db.Find(actor, number, ct)).SingleOrDefault();
            if (booking is null) return BookingAbsent();
            if (booking.Status != "Pending") return Conflict("This booking already has a final decision.");
            var now = clock.GetUtcNow();
            if (input.DecisionStatus == "Confirmed" &&
                !CollectionWindows.IsOpen(booking.CollectionDate, booking.CollectionWindow, now))
                return Conflict("This collection window has already started.");
            var updated = await db.Decide(number, input.DecisionStatus, now, ct);
            return updated is null ? Conflict("The booking changed or the slot was taken. Refresh and check again.")
                                   : Results.Ok(updated);
        });
    }

    private static IResult BookingAbsent() => Results.Problem(statusCode: 404, title: "Booking unavailable.");
}
