// THROWAWAY Day-0 spike (docs/spec/08-deployment-and-day0.md). It proves the free host can run what Mawid needs.
// It deliberately returns detailed error messages to make diagnosis easy: delete the site after the spike.
using System.Diagnostics;
using System.Net.Http.Json;
using System.Runtime;
using System.Runtime.InteropServices;
using Day0Api;
using Day0Api.Data;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using NodaTime;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<Day0Context>(options => options.UseSqlServer(
    builder.Configuration.GetConnectionString("Default") ?? "Server=(not configured)",
    sql => sql.EnableRetryOnFailure(2)));
builder.Services.AddHttpClient();
builder.Services.AddSignalR(o => o.KeepAliveInterval = TimeSpan.FromSeconds(15));
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownProxies.Clear();
    o.KnownIPNetworks.Clear();
});

var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(o => o.AddPolicy("spike", p => p.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod()));

var app = builder.Build();
var started = DateTime.UtcNow;

app.UseForwardedHeaders();
app.UseCors("spike");
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/", () => Results.Json(new
{
    spike = "mawid-day0",
    endpoints = new[] { "GET /health", "GET /diag", "GET /db", "GET /cors", "GET /outbound", "POST /email-test?to=you@example.com", "GET /signalr.html", "WS /hubs/echo" },
}));

// 1. Alive without any dependency.
app.MapGet("/health", () => Results.Text("ok"));

// 8/9/10. Runtime facts: memory, GC, uptime, forwarded headers, time-zone conversion.
app.MapGet("/diag", (HttpContext http) =>
{
    var process = Process.GetCurrentProcess();

    // 2026-11-02 10:00 Africa/Cairo (UTC+2 on that date) must be 08:00Z.
    var local = new LocalDateTime(2026, 11, 2, 10, 0);
    string noda;
    try
    {
        noda = DateTimeZoneProviders.Tzdb["Africa/Cairo"].AtStrictly(local).ToInstant().ToString();
    }
    catch (Exception ex)
    {
        noda = "ERROR: " + ex.Message;
    }

    string tzInfo = "ERROR: no matching system time zone";
    foreach (var id in new[] { "Africa/Cairo", "Egypt Standard Time" })
    {
        try
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById(id);
            var utc = TimeZoneInfo.ConvertTimeToUtc(new DateTime(2026, 11, 2, 10, 0, 0, DateTimeKind.Unspecified), zone);
            tzInfo = $"{id}: {utc:O}";
            break;
        }
        catch (Exception ex)
        {
            tzInfo = $"ERROR ({id}): {ex.GetType().Name}";
        }
    }

    return Results.Json(new
    {
        runtime = RuntimeInformation.FrameworkDescription,
        os = RuntimeInformation.OSDescription,
        architecture = RuntimeInformation.ProcessArchitecture.ToString(),
        processId = Environment.ProcessId,
        processorCount = Environment.ProcessorCount,
        environment = app.Environment.EnvironmentName,
        contentRoot = app.Environment.ContentRootPath,
        invariantGlobalization = AppContext.TryGetSwitch("System.Globalization.Invariant", out var invariant) && invariant,
        nowUtc = DateTime.UtcNow,
        processStartedUtc = started,
        uptimeSeconds = (long)(DateTime.UtcNow - started).TotalSeconds,
        workingSetMb = Math.Round(process.WorkingSet64 / 1024d / 1024d, 1),
        privateMemoryMb = Math.Round(process.PrivateMemorySize64 / 1024d / 1024d, 1),
        gc = new
        {
            isServerGc = GCSettings.IsServerGC,
            latencyMode = GCSettings.LatencyMode.ToString(),
            heapMb = Math.Round(GC.GetTotalMemory(false) / 1024d / 1024d, 1),
            gen0Collections = GC.CollectionCount(0),
        },
        forwarded = new
        {
            remoteIp = http.Connection.RemoteIpAddress?.ToString(),
            scheme = http.Request.Scheme,
            host = http.Request.Host.ToString(),
            xForwardedFor = http.Request.Headers["X-Forwarded-For"].ToString(),
            xForwardedProto = http.Request.Headers["X-Forwarded-Proto"].ToString(),
        },
        timeZone = new
        {
            expectedUtc = "2026-11-02T08:00:00Z",
            nodaTime = noda,
            timeZoneInfo = tzInfo,
        },
    });
});

// 3. EF Core migration + insert + SQL Server version/compatibility.
app.MapGet("/db", async (Day0Context db, CancellationToken ct) =>
{
    try
    {
        await db.Database.MigrateAsync(ct);
        db.Day0Checks.Add(new Day0Check { CreatedAtUtc = DateTime.UtcNow, Note = "day0 /db check" });
        await db.SaveChangesAsync(ct);

        var version = await db.Database.SqlQueryRaw<string>("SELECT @@VERSION AS Value").FirstAsync(ct);
        var compat = await db.Database.SqlQueryRaw<int>("SELECT CAST(compatibility_level AS int) AS Value FROM sys.databases WHERE name = DB_NAME()").FirstAsync(ct);
        return Results.Json(new
        {
            ok = true,
            sqlServerVersion = version,
            compatibilityLevel = compat,
            rowCount = await db.Day0Checks.CountAsync(ct),
            appliedMigrations = await db.Database.GetAppliedMigrationsAsync(ct),
        });
    }
    catch (Exception ex)
    {
        return Results.Json(new { ok = false, error = ex.GetType().Name, message = ex.GetBaseException().Message }, statusCode: 500);
    }
});

// 5. CORS: call this from http://localhost:3000 and from a Vercel origin listed in Cors__AllowedOrigins__N.
app.MapGet("/cors", (HttpContext http) => Results.Json(new
{
    ok = true,
    origin = http.Request.Headers.Origin.ToString(),
    allowedOrigins = origins,
})).RequireCors("spike");

// 7 (outbound HTTPS in general).
app.MapGet("/outbound", async (IHttpClientFactory factory, CancellationToken ct) =>
{
    var watch = Stopwatch.StartNew();
    try
    {
        var response = await factory.CreateClient().GetAsync("https://example.com", ct);
        return Results.Json(new { ok = response.IsSuccessStatusCode, status = (int)response.StatusCode, elapsedMs = watch.ElapsedMilliseconds });
    }
    catch (Exception ex)
    {
        return Results.Json(new { ok = false, error = ex.GetType().Name, message = ex.GetBaseException().Message, elapsedMs = watch.ElapsedMilliseconds }, statusCode: 502);
    }
});

// 4. One email through Brevo's HTTP API (Brevo__ApiKey, Brevo__SenderEmail).
app.MapPost("/email-test", async (string? to, IHttpClientFactory factory, IConfiguration config, CancellationToken ct) =>
{
    var apiKey = config["Brevo:ApiKey"];
    var sender = config["Brevo:SenderEmail"];
    if (string.IsNullOrWhiteSpace(to) || !to.Contains('@'))
    {
        return Results.Json(new { ok = false, error = "Pass ?to=an@email.address" }, statusCode: 400);
    }

    if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(sender))
    {
        return Results.Json(new { ok = false, error = "Brevo__ApiKey and Brevo__SenderEmail are not configured" }, statusCode: 500);
    }

    var watch = Stopwatch.StartNew();
    try
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.brevo.com/v3/smtp/email")
        {
            Content = JsonContent.Create(new
            {
                sender = new { name = "Mawid Day-0", email = sender },
                to = new[] { new { email = to } },
                subject = "Mawid Day-0 spike: email works",
                htmlContent = $"<p>If you read this, outbound HTTPS to Brevo works from the host. Sent {DateTime.UtcNow:O}.</p>",
            }),
        };
        request.Headers.Add("api-key", apiKey);
        var response = await factory.CreateClient().SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        return Results.Json(
            new { ok = response.IsSuccessStatusCode, status = (int)response.StatusCode, body = body.Length > 300 ? body[..300] : body, elapsedMs = watch.ElapsedMilliseconds },
            statusCode: response.IsSuccessStatusCode ? 200 : 502);
    }
    catch (Exception ex)
    {
        return Results.Json(new { ok = false, error = ex.GetType().Name, message = ex.GetBaseException().Message, elapsedMs = watch.ElapsedMilliseconds }, statusCode: 502);
    }
});

// 6. SignalR echo: the hub reports which transport the connection really uses.
app.MapHub<EchoHub>("/hubs/echo").RequireCors("spike");

app.Run();
