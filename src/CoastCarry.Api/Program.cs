using System.Net;
using System.Text.Json.Serialization;
using CoastCarry.Api;
using CoastCarry.Api.Data;
using CoastCarry.Api.Domain;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.RateLimiting;
using Npgsql;

string? stage = null;
try
{
    if (args is ["--diagnose"])
    {
        await LocalSetup.Diagnose();
        return 0;
    }
    if (args.Length != 0)
    {
        Console.Error.WriteLine("Unknown option. Use --diagnose for the read-only database check.");
        return 2;
    }
    var connection = await LocalSetup.Configure();
    stage = "Connecting as coast_carry_m2_app and preparing the quote and booking tables";
    var access = new MoverSetup();
    await using var app = await QuoteApi.Create(connection, access, 5188);
    stage = "Starting the web server on port 5188";
    await app.StartAsync();
    Console.WriteLine("\nCoast & Carry M3A  |  Local demo  |  http://127.0.0.1:5188");
    if (!await app.Services.GetRequiredService<AccountStore>().HasMover(CancellationToken.None))
        Console.WriteLine($"First mover invitation (private, one use): {access.Invitation}");
    Console.WriteLine("Use sample details and unique demo passwords. Ctrl+C stops the app.");
    await app.WaitForShutdownAsync();
    return 0;
}
catch (Exception ex)
{
    // Only emit structured error categories. Driver messages and SQL may contain secrets.
    string detail = ex switch
    {
        PostgresException { SqlState: "28P01" } => "PostgreSQL 28P01. The server rejected the login password.",
        PostgresException pg => $"PostgreSQL {pg.SqlState}.",
        InvalidOperationException when ex.Message.StartsWith("No password was received.", StringComparison.Ordinal)
            => "No password was received. Type it at the hidden prompt before pressing Enter.",
        InvalidOperationException when ex.Message.StartsWith("Existing Coast & Carry database", StringComparison.Ordinal)
            => "Existing database or role. First setup stopped without changes.",
        _ when ex.GetBaseException() is System.Net.Sockets.SocketException socket => $"Socket error {socket.SocketErrorCode}.",
        _ when ex.GetBaseException() is TimeoutException => "The operation timed out.",
        _ when ex.GetBaseException() is System.Security.Authentication.AuthenticationException => "Secure connection negotiation failed.",
        _ when ex is UnauthorizedAccessException => "Local file access denied.",
        _ when ex is System.Text.Json.JsonException => "Check the saved local settings format.",
        _ => "See the troubleshooting notes in README.md."
    };
    var types = new List<string>();
    for (Exception? e = ex; e is not null; e = e.InnerException)
        types.Add(e.GetType().Name);
    Console.Error.WriteLine($"STEP  {stage ?? LocalSetup.Stage}");
    Console.Error.WriteLine($"ERROR {detail}");
    Console.Error.WriteLine($"TYPE  {string.Join(" -> ", types)}");
    return 1;
}

public static partial class QuoteApi
{
    public static async Task<WebApplication> Create(string connection, MoverSetup access, int port, TimeProvider? clock = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = [],
            EnvironmentName = "Production",
            ApplicationName = typeof(QuoteApi).Assembly.FullName
        });
        builder.Configuration.Sources.Clear();
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.Listen(IPAddress.Loopback, port);
            options.Limits.MaxRequestBodySize = 32 * 1024;
            options.AddServerHeader = false;
        });
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.Services.ConfigureHttpJsonOptions(o =>
        {
            o.SerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
            o.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
        });
        builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connection));
        builder.Services.AddSingleton<QuoteStore>();
        builder.Services.AddSingleton<BookingStore>();
        builder.Services.AddSingleton<AccountStore>();
        builder.Services.AddSingleton(access);
        builder.Services.AddSingleton(clock ?? TimeProvider.System);
        builder.Services.AddSingleton<TabSessions>();
        builder.Services.AddRateLimiter(options =>
        {
            // One instance on loopback, shared by all tabs. Do not queue expensive password work.
            options.RejectionStatusCode = 429;
            options.AddFixedWindowLimiter("accounts", limit =>
            {
                limit.PermitLimit = 20;
                limit.Window = TimeSpan.FromMinutes(1);
                limit.QueueLimit = 0;
            });
        });
        var app = builder.Build();
        try { await app.Services.GetRequiredService<QuoteStore>().Migrate(CancellationToken.None); }
        catch { await app.DisposeAsync(); throw; }

        app.UseExceptionHandler(error => error.Run(async context =>
        {
            var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;
            var code = exception switch
            {
                BadHttpRequestException bad => bad.StatusCode,
                NpgsqlException => 503,
                _ => 500
            };
            await Results.Problem(statusCode: code, title: "Request could not be completed.").ExecuteAsync(context);
        }));
        app.UseRouting();
        app.Use(async (context, next) =>
        {
            var host = context.Request.Host.Host;
            if (host != "127.0.0.1" && host != "localhost")
            {
                context.Response.StatusCode = 400;
                return;
            }
            context.Response.Headers["Content-Security-Policy"] =
                "default-src 'self'; style-src 'self' 'unsafe-inline'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
            context.Response.Headers["X-Content-Type-Options"] = "nosniff";
            context.Response.Headers.CacheControl = "no-store";
            if (context.Request.Path.StartsWithSegments("/api"))
            {
                var request = context.Request;
                // Browsers cannot send this header cross-origin without a successful preflight.
                if (request.Headers["X-Coast-Client"] != "web" ||
                    (request.Headers.TryGetValue("Origin", out var origin) &&
                     origin != $"{request.Scheme}://{request.Host}"))
                {
                    context.Response.StatusCode = 403;
                    return;
                }
                if (context.GetEndpoint()?.Metadata.GetMetadata<PublicAccountAction>() is null)
                {
                    var sessions = context.RequestServices.GetRequiredService<TabSessions>();
                    var actor = sessions.Identify(request);
                    if (actor is null)
                    {
                        await Results.Problem(statusCode: 401, title: "Please sign in again.").ExecuteAsync(context);
                        return;
                    }
                    context.Items[typeof(SessionUser)] = actor;
                }
            }
            await next();
        });
        app.UseRateLimiter();
        app.MapAccountEndpoints();
        MapBookingEndpoints(app);
        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.MapGet("/health", async (QuoteStore store, CancellationToken ct) =>
            await store.Ready(ct) ? Results.Ok(new { status = "ready", database = "PostgreSQL" }) : Results.StatusCode(503));
        app.MapGet("/api/me", (HttpContext c) => Results.Ok(c.Items[typeof(SessionUser)]));
        app.MapGet("/api/quotes", (HttpContext c, QuoteStore db, CancellationToken ct) =>
            db.Find(Who(c), null, ct));
        app.MapGet("/api/quotes/{number:long}", async (long number, HttpContext c, QuoteStore db, CancellationToken ct) =>
            (await db.Find(Who(c), number, ct)).FirstOrDefault() is { } q ? Results.Ok(q) : Absent());

        app.MapPost("/api/quotes", async (RequestQuote request, HttpContext c, QuoteStore db, TimeProvider clock, CancellationToken ct) =>
        {
            var actor = Who(c);
            if (actor.IsMover) return Denied();
            if (Rates.Validate(request, Rates.LocalDate(clock.GetUtcNow())) is { } error) return Invalid(error);
            var (q, created) = await db.Submit(actor, request, ct);
            if (q is null) return Conflict("This request ID already belongs to a different move.");
            return created ? Results.Created($"/api/quotes/{q.Number}", q) : Results.Ok(q);
        });
        app.MapPost("/api/quotes/{number:long}/offer", async (long number, Offer input, HttpContext c, QuoteStore db, CancellationToken ct) =>
        {
            var actor = Who(c);
            if (!actor.IsMover) return Denied();
            if (input.Amount is < 1 or > 999999 || !Rates.Text(input.Comment, 0, 400))
                return Invalid("Use R1 to R999 999 in whole rand and a note up to 400 characters.");
            var q = await db.MakeOffer(number, input, ct);
            return q is null ? await Miss(db, actor, number, ct) : Results.Ok(q);
        });
        app.MapPost("/api/quotes/{number:long}/decision", async (long number, Decision input, HttpContext c, QuoteStore db, CancellationToken ct) =>
        {
            var actor = Who(c);
            if (actor.IsMover) return Denied();
            if (input.DecisionStatus is not ("Accepted" or "Declined"))
                return Invalid("Choose Accepted or Declined.");
            var q = await db.Decide(actor, number, input, ct);
            return q is null ? await Miss(db, actor, number, ct) : Results.Ok(q);
        });
        return app;
    }

    private static Actor Who(HttpContext c) => ((SessionUser)c.Items[typeof(SessionUser)]!).AsActor();
    private static IResult Invalid(string reason) => Results.Problem(statusCode: 400, title: reason);
    private static IResult Denied() => Results.Problem(statusCode: 403, title: "This role cannot perform that action.");
    private static IResult Absent() => Results.Problem(statusCode: 404, title: "Quote unavailable.");
    private static IResult Conflict(string reason) => Results.Problem(statusCode: 409, title: reason);
    private static async Task<IResult> Miss(QuoteStore store, Actor actor, long number, CancellationToken ct) =>
        (await store.Find(actor, number, ct)).Count == 0 ? Absent() :
            Conflict("This quote is no longer in the required state. Refresh to see its status.");
}
