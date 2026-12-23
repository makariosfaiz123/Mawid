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

// Public pages: Google's OAuth consent screen needs a home page and a privacy policy link.
const string PageStyle = "<style>body{font-family:system-ui,sans-serif;max-width:42rem;margin:3rem auto;padding:0 1rem;line-height:1.6;color:#222}</style>";
app.MapGet("/", () => Results.Content(
    "<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>Mawid</title>" + PageStyle + "</head><body>"
    + "<h1>Mawid (موعد)</h1>"
    + "<p>Mawid is an online appointment-booking platform for small businesses such as salons, barbers, clinics, tutoring centers and sports courts. "
    + "Customers book a time slot online and receive a confirmation and reminder email.</p>"
    + "<p>This is a portfolio project. <a href=\"/privacy\">Privacy policy</a></p></body></html>", "text/html; charset=utf-8"));

app.MapGet("/privacy", () => Results.Content(
    "<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>Mawid privacy policy</title>" + PageStyle + "</head><body>"
    + "<h1>Mawid privacy policy</h1>"
    + "<p><strong>What we collect.</strong> When you book an appointment we store your name, phone number and email address, and the booking details (service, staff member, time).</p>"
    + "<p><strong>Why.</strong> Only to create and manage your booking and to send you a confirmation, reminder or cancellation email. We use the Gmail API with the send-only permission to deliver those emails; we do not read any mailbox.</p>"
    + "<p><strong>Sharing.</strong> We do not sell or share your data with third parties, except the email delivery service needed to send your messages.</p>"
    + "<p><strong>Retention and deletion.</strong> You can cancel a booking at any time through the link in your email. To have your data deleted, write to the contact address on this site's operator.</p>"
    + "<p><strong>Security.</strong> Data is stored in a password-protected database and transmitted over HTTPS.</p>"
    + "<p><a href=\"/\">Back</a></p></body></html>", "text/html; charset=utf-8"));

app.MapGet("/spike", () => Results.Json(new
{
    spike = "mawid-day0",
    endpoints = new[] { "GET /health", "GET /diag", "GET /db", "GET /cors", "GET /outbound", "POST /email-test?to=you@example.com", "POST /email-test-gmail", "GET /signalr.html", "WS /hubs/echo" },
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

// 4b. One email through the Gmail API (Gmail__ClientId, Gmail__ClientSecret, Gmail__RefreshToken, Gmail__SenderEmail).
// Public endpoint, so it only ever sends to the owner's own address (Gmail:SenderEmail), never to a caller-chosen one.
app.MapPost("/email-test-gmail", async (IHttpClientFactory factory, IConfiguration config, CancellationToken ct) =>
{
    var clientId = config["Gmail:ClientId"];
    var clientSecret = config["Gmail:ClientSecret"];
    var refreshToken = config["Gmail:RefreshToken"];
    var sender = config["Gmail:SenderEmail"];
    if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret)
        || string.IsNullOrWhiteSpace(refreshToken) || string.IsNullOrWhiteSpace(sender))
    {
        return Results.Json(new { ok = false, error = "Gmail__ClientId, Gmail__ClientSecret, Gmail__RefreshToken and Gmail__SenderEmail are not all configured" }, statusCode: 500);
    }

    static string Cut(string text) => text.Length > 300 ? text[..300] : text;
    var watch = Stopwatch.StartNew();
    try
    {
        var http = factory.CreateClient();
        using var tokenRequest = new HttpRequestMessage(HttpMethod.Post, "https://oauth2.googleapis.com/token")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = clientId,
                ["client_secret"] = clientSecret,
                ["refresh_token"] = refreshToken,
                ["grant_type"] = "refresh_token",
            }),
        };
        using var tokenResponse = await http.SendAsync(tokenRequest, ct);
        var tokenBody = await tokenResponse.Content.ReadAsStringAsync(ct);
        if (!tokenResponse.IsSuccessStatusCode)
        {
            return Results.Json(new { ok = false, stage = "token", status = (int)tokenResponse.StatusCode, body = Cut(tokenBody), elapsedMs = watch.ElapsedMilliseconds }, statusCode: 502);
        }

        using var tokenJson = System.Text.Json.JsonDocument.Parse(tokenBody);
        var accessToken = tokenJson.RootElement.GetProperty("access_token").GetString();

        var mime = $"From: Mawid Day-0 <{sender}>\r\nTo: {sender}\r\nSubject: Mawid Day-0 spike: Gmail API works\r\n"
            + "MIME-Version: 1.0\r\nContent-Type: text/plain; charset=UTF-8\r\n\r\n"
            + $"If you read this, outbound HTTPS to the Gmail API works from the host. Sent {DateTime.UtcNow:O}.\r\n";
        var raw = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(mime)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        using var sendRequest = new HttpRequestMessage(HttpMethod.Post, "https://gmail.googleapis.com/gmail/v1/users/me/messages/send")
        {
            Content = JsonContent.Create(new { raw }),
        };
        sendRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
        using var sendResponse = await http.SendAsync(sendRequest, ct);
        var sendBody = await sendResponse.Content.ReadAsStringAsync(ct);
        return Results.Json(
            new { ok = sendResponse.IsSuccessStatusCode, stage = "send", status = (int)sendResponse.StatusCode, body = Cut(sendBody), elapsedMs = watch.ElapsedMilliseconds },
            statusCode: sendResponse.IsSuccessStatusCode ? 200 : 502);
    }
    catch (Exception ex)
    {
        return Results.Json(new { ok = false, error = ex.GetType().Name, message = ex.GetBaseException().Message, elapsedMs = watch.ElapsedMilliseconds }, statusCode: 502);
    }
});

// 6. SignalR echo: the hub reports which transport the connection really uses.
app.MapHub<EchoHub>("/hubs/echo").RequireCors("spike");

app.Run();
