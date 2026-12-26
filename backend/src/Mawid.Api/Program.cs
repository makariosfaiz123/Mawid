using System.Text.Json.Serialization;
using Mawid.Api.Configuration;
using Mawid.Api.Http;
using Mawid.Api.Realtime;
using Mawid.Application;
using Mawid.Application.Abstractions;
using Mawid.Application.Services;
using Mawid.Infrastructure;
using Mawid.Infrastructure.Persistence;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.HttpOverrides;
using Scalar.AspNetCore;
using Serilog;

const int MaxRequestBodyBytes = 100 * 1024;

var builder = WebApplication.CreateBuilder(args);
StartupConfigValidator.Validate(builder.Configuration);
var configuration = builder.Configuration;

builder.Host.UseSerilog((context, _, logger) =>
{
    logger
        .MinimumLevel.Information()
        .MinimumLevel.Override("Microsoft.AspNetCore", Serilog.Events.LogEventLevel.Warning)
        .MinimumLevel.Override("Microsoft.EntityFrameworkCore", Serilog.Events.LogEventLevel.Warning)
        .Enrich.FromLogContext()
        .WriteTo.Console();

    if (context.Configuration.GetValue("Logging:WriteToFile", true))
    {
        try
        {
            logger.WriteTo.File(
                "logs/mawid-.log",
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 7,
                fileSizeLimitBytes: 10 * 1024 * 1024,
                rollOnFileSizeLimit: true,
                shared: true);
        }
        catch (Exception ex)
        {
            // A host without a writable log folder must still run.
            Console.Error.WriteLine($"File logging disabled: {ex.Message}");
        }
    }
});

// The host terminates TLS and the app runs in-process under IIS in production: cap request bodies in both servers.
builder.WebHost.ConfigureKestrel(options =>
{
    options.AddServerHeader = false;
    options.Limits.MaxRequestBodySize = MaxRequestBodyBytes;
});
builder.Services.Configure<IISServerOptions>(options => options.MaxRequestBodySize = MaxRequestBodyBytes);

// Off by default: the production host (MonsterASP) already gives the real client IP and passes client-sent
// X-Forwarded-* headers through, so trusting them would let anyone dodge the per-IP rate limits. Turn it on only
// behind a proxy that overwrites these headers.
var trustForwardedHeaders = configuration.GetValue("Features:TrustForwardedHeaders", false);
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownProxies.Clear(); // the proxy's address is not known in advance
    options.KnownIPNetworks.Clear();
});

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
builder.Services.AddSingleton(new AppLinks(configuration["App:PublicWebBaseUrl"]!));
builder.Services.AddSignalR(options =>
{
    options.KeepAliveInterval = TimeSpan.FromSeconds(15);
    options.EnableDetailedErrors = false;
});
builder.Services.AddSingleton<IRealtimeNotifier, SignalRRealtimeNotifier>();

builder.Services.AddSingleton(new JobOptions(TimeSpan.FromSeconds(configuration.GetValue("Jobs:BudgetSeconds", 25.0))));
builder.Services.AddSingleton(new PasswordResetOptions(configuration["Seed:DemoOwnerEmail"]));
builder.Services.AddApplication();
builder.Services.AddInfrastructure(configuration);
builder.Services.AddMawidAuthentication();
builder.Services.AddMawidRateLimiting(configuration);
builder.Services.AddMawidOpenApi();

var allowedOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options => options.AddPolicy(CorsPolicies.Web, policy => policy
    .WithOrigins(allowedOrigins)
    .AllowAnyHeader()
    .AllowAnyMethod()
    .WithExposedHeaders("Idempotent-Replayed", "Retry-After")));

builder.Services
    .AddControllers(options => options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true)
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = ExceptionHandling.InvalidModelState;
        options.SuppressMapClientErrors = true; // body-less 4xx results get our problem body (with `code`) from UseStatusCodePages
    })
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

if (configuration.GetValue("Features:InitializeDatabase", true))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync(CancellationToken.None);
}

app.UseSerilogRequestLogging();
if (trustForwardedHeaders)
{
    app.UseForwardedHeaders();
}

app.UseExceptionHandler(new ExceptionHandlerOptions { ExceptionHandler = ExceptionHandling.HandleAsync });
app.UseStatusCodePages(ExceptionHandling.WriteStatusCodeProblemAsync);

app.Use(async (context, next) =>
{
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    await next();
});

if (configuration.GetValue("Features:HttpsRedirection", false))
{
    app.UseHttpsRedirection();
}

app.UseCors(CorsPolicies.Web);
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapSitePages();

// Default negotiation: WebSockets, then Server-Sent Events, then Long Polling (apply Day-0 findings if the host blocks one).
app.MapHub<PublicHub>("/hubs/public").RequireCors(CorsPolicies.Web);
app.MapHub<OwnerHub>("/hubs/owner").RequireCors(CorsPolicies.Web);

if (configuration.GetValue("Features:ExposeApiDocs", true))
{
    app.MapOpenApi();
    app.MapScalarApiReference("/docs", options => options
        .WithTitle("Mawid API")
        .WithOpenApiRoutePattern("/openapi/{documentName}.json"));
}

app.Run();

/// <summary>Entry point marker so integration tests can host the app with <c>WebApplicationFactory</c>.</summary>
public partial class Program;

public static class CorsPolicies
{
    public const string Web = "web";
}
