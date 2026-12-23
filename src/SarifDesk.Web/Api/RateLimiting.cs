using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using SarifDesk.Web.Auth;

namespace SarifDesk.Web.Api;

/// <summary>
/// Fixed one-minute windows: per API key for <c>/api</c>, per client address for login (SEC-009).
/// </summary>
public static class RateLimiting
{
    /// <summary>Every API route except upload.</summary>
    public const string Api = "api";

    /// <summary>SARIF upload.</summary>
    public const string Ingest = "ingest";

    /// <summary>Dashboard login (used from M3).</summary>
    public const string Login = "login";

    /// <summary>Registers the three policies; limits come from <c>SarifDesk:RateLimits</c>.</summary>
    public static IServiceCollection AddSarifDeskRateLimiting(this IServiceCollection services) =>
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = (context, _) =>
            {
                var wait = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter)
                    ? retryAfter
                    : TimeSpan.FromMinutes(1);
                context.HttpContext.Response.Headers.RetryAfter =
                    Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
                return ValueTask.CompletedTask;
            };
            AddPolicy(options, Api, "ApiPerMinute", 120);
            AddPolicy(options, Ingest, "IngestPerMinute", 10);
            AddPolicy(options, Login, "LoginPerMinute", 5);
        });

    private static void AddPolicy(RateLimiterOptions options, string name, string setting, int fallback) =>
        options.AddPolicy(name, context =>
        {
            var caller = context.User.FindFirstValue(ApiKeyAuthenticationHandler.KeyIdClaim)
                ?? context.Connection.RemoteIpAddress?.ToString()
                ?? "unknown";
            return RateLimitPartition.GetFixedWindowLimiter(caller, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = ReadLimit(context.RequestServices.GetRequiredService<IConfiguration>(), setting, fallback),
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
            });
        });

    // Unset, blank (as in .env.example) or nonsense values mean the documented default.
    private static int ReadLimit(IConfiguration configuration, string setting, int fallback) =>
        int.TryParse(configuration[$"SarifDesk:RateLimits:{setting}"], NumberStyles.None, CultureInfo.InvariantCulture, out var limit)
        && limit > 0
            ? limit
            : fallback;
}
