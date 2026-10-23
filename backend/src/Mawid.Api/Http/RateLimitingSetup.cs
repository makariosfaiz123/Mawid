using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace Mawid.Api.Http;

public static class RateLimitPolicies
{
    public const string PublicRead = "public-read";
    public const string BookingWrite = "booking-write";
    public const string Auth = "auth";
    public const string AuthRefresh = "auth-refresh";
}

public static class RateLimitingSetup
{
    /// <summary>
    /// Per-client-IP fixed-window limits (docs/spec/04-api.md). Everything is configurable under
    /// <c>RateLimiting:*</c> so tests can relax or tighten the limits; <c>RateLimiting:Enabled=false</c> switches them off.
    /// </summary>
    public static IServiceCollection AddMawidRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection("RateLimiting");
        var enabled = section.GetValue("Enabled", true);

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, _) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter =
                        ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
                }

                await ProblemFactory.WriteAsync(
                    context.HttpContext,
                    ProblemFactory.Create(
                        context.HttpContext,
                        StatusCodes.Status429TooManyRequests,
                        "rate_limited",
                        "Too many requests.",
                        "You are sending requests too quickly. Wait for the time in Retry-After and try again."));
            };

            void Policy(string name, int permits, TimeSpan window) =>
                options.AddPolicy(name, http => enabled
                    ? RateLimitPartition.GetFixedWindowLimiter(
                        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                        _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = permits,
                            Window = window,
                            QueueLimit = 0,
                            AutoReplenishment = true,
                        })
                    : RateLimitPartition.GetNoLimiter(name));

            Policy(RateLimitPolicies.PublicRead,
                section.GetValue("PublicReadPerMinute", 120), TimeSpan.FromMinutes(1));
            Policy(RateLimitPolicies.BookingWrite,
                section.GetValue("BookingWritePermits", 10), TimeSpan.FromMinutes(section.GetValue("BookingWriteWindowMinutes", 10)));
            Policy(RateLimitPolicies.Auth,
                section.GetValue("AuthPerMinute", 10), TimeSpan.FromMinutes(1));
            Policy(RateLimitPolicies.AuthRefresh,
                section.GetValue("RefreshPerMinute", 30), TimeSpan.FromMinutes(1));
        });

        return services;
    }
}
