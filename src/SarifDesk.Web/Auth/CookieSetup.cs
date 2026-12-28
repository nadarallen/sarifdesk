using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using SarifDesk.Web.Application;

namespace SarifDesk.Web.Auth;

/// <summary>
/// Configures cookie authentication and antiforgery for the read-only dashboard (SEC-010).
/// </summary>
public static class CookieSetup
{
    /// <summary>Cookie authentication scheme name.</summary>
    public const string SchemeName = CookieAuthenticationDefaults.AuthenticationScheme;

    private static readonly Action<ILogger, Exception?> LogInsecureCookies = LoggerMessage.Define(
        LogLevel.Warning,
        new EventId(1, "InsecureCookiesEnabled"),
        "SarifDesk:AllowInsecureCookies is enabled; login and antiforgery cookies are not marked Secure. Use only for local HTTP demos, never on a server.");

    /// <summary>Logs a startup warning when insecure cookies are enabled.</summary>
    public static void LogWarningInsecureCookies(this ILogger logger) => LogInsecureCookies(logger, null);

    /// <summary>
    /// Registers the dashboard cookie scheme, the <see cref="ScopePolicies.Dashboard"/> policy,
    /// and strict antiforgery cookies.
    /// </summary>
    public static IServiceCollection AddDashboardAuth(
        this IServiceCollection services,
        IHostEnvironment environment,
        IConfiguration configuration)
    {
        var allowInsecure = string.Equals(
            configuration["SarifDesk:AllowInsecureCookies"],
            "true",
            StringComparison.Ordinal);
        var alwaysSecure = !environment.IsDevelopment() && !allowInsecure;
        var securePolicy = alwaysSecure ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;

        services.AddAuthentication()
            .AddCookie(SchemeName, options =>
            {
                options.Cookie.Name = alwaysSecure ? "__Host-sarifdesk" : "sarifdesk";
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Strict;
                options.Cookie.SecurePolicy = securePolicy;
                options.Cookie.Path = "/";
                options.ExpireTimeSpan = TimeSpan.FromHours(8);
                options.SlidingExpiration = true;
                options.LoginPath = "/login";
                options.AccessDeniedPath = "/login";
                options.Events = new CookieAuthenticationEvents
                {
                    OnValidatePrincipal = ValidatePrincipalAsync,
                };
            });

        services.AddOptions<CookieAuthenticationOptions>(SchemeName)
            .Configure<TimeProvider>((options, time) => options.TimeProvider = time);

        services.AddAuthorizationBuilder()
            .AddPolicy(ScopePolicies.Dashboard, policy => policy
                .AddAuthenticationSchemes(SchemeName)
                .RequireAuthenticatedUser()
                .RequireClaim(ApiKeyAuthenticationHandler.ScopeClaim, "read", "triage"));

        services.AddAntiforgery(options =>
        {
            options.Cookie.Name = alwaysSecure ? "__Host-sarifdesk-af" : "sarifdesk-af";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.SecurePolicy = securePolicy;
            options.Cookie.Path = "/";
        });

        return services;
    }

    /// <summary>
    /// Builds a <see cref="ClaimsPrincipal"/> for a validated key.
    /// </summary>
    public static ClaimsPrincipal CreatePrincipal(ValidatedKey key)
    {
        var claims = key.Scopes.Select(scope => new Claim(ApiKeyAuthenticationHandler.ScopeClaim, scope))
            .Append(new Claim(ApiKeyAuthenticationHandler.KeyIdClaim, key.KeyId))
            .Append(new Claim(ApiKeyAuthenticationHandler.KeyUidClaim, key.Id.ToString()));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName));
    }

    private static async Task ValidatePrincipalAsync(CookieValidatePrincipalContext context)
    {
        var path = context.Request.Path;
        if (path.StartsWithSegments("/api") || path.StartsWithSegments("/health"))
        {
            return;
        }

        var uidRaw = context.Principal?.FindFirstValue(ApiKeyAuthenticationHandler.KeyUidClaim);
        if (!Guid.TryParse(uidRaw, out var keyUid))
        {
            await RejectAsync(context);
            return;
        }

        var keys = context.HttpContext.RequestServices.GetRequiredService<KeyService>();
        var active = await keys.FindActiveByIdAsync(keyUid, context.HttpContext.RequestAborted);
        if (active is null || !active.Scopes.Any(s => s is "read" or "triage"))
        {
            await RejectAsync(context);
            return;
        }

        context.ReplacePrincipal(CreatePrincipal(active));
    }

    private static async Task RejectAsync(CookieValidatePrincipalContext context)
    {
        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(SchemeName);
    }
}
