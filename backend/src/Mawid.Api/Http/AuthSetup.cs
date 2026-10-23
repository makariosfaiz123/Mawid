using Mawid.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Mawid.Api.Http;

public static class AuthSetup
{
    public const string HubsPrefix = "/hubs";

    public static IServiceCollection AddMawidAuthentication(this IServiceCollection services)
    {
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();

        // Configured lazily so the signing key is read from the final configuration (and TimeProvider is injectable).
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>, TimeProvider>((options, jwtOptions, time) =>
            {
                var jwt = jwtOptions.Value;
                var skew = TimeSpan.FromSeconds(30);

                options.MapInboundClaims = false; // keep "sub" / "role" as issued
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(jwt.KeyBytes),
                    ValidateLifetime = true,
                    RequireExpirationTime = true,
                    ClockSkew = skew,
                    NameClaimType = "name",
                    RoleClaimType = "role",
                    LifetimeValidator = (notBefore, expires, _, _) =>
                    {
                        var now = time.GetUtcNow().UtcDateTime;
                        return expires.HasValue
                               && now <= expires.Value.ToUniversalTime() + skew
                               && (!notBefore.HasValue || now >= notBefore.Value.ToUniversalTime() - skew);
                    },
                };

                options.Events = new JwtBearerEvents
                {
                    // Browsers cannot set headers on WebSocket/SSE, so hubs (and only hubs) accept ?access_token=.
                    OnMessageReceived = context =>
                    {
                        var token = context.Request.Query["access_token"];
                        if (!string.IsNullOrEmpty(token) && context.HttpContext.Request.Path.StartsWithSegments(HubsPrefix))
                        {
                            context.Token = token;
                        }

                        return Task.CompletedTask;
                    },
                    OnChallenge = async context =>
                    {
                        context.HandleResponse();
                        await ProblemFactory.WriteAsync(
                            context.HttpContext,
                            ProblemFactory.Create(
                                context.HttpContext, StatusCodes.Status401Unauthorized, "unauthorized", "Authentication is required."));
                    },
                    OnForbidden = context => ProblemFactory.WriteAsync(
                        context.HttpContext,
                        ProblemFactory.Create(
                            context.HttpContext, StatusCodes.Status403Forbidden, "forbidden", "Access is forbidden.")),
                };
            });

        services.AddAuthorization();
        return services;
    }
}
