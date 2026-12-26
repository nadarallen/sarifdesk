using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;

namespace SarifDesk.Web.Auth;

/// <summary>
/// Authorization policies that map API routes to key scopes (SEC-008).
/// </summary>
public static class ScopePolicies
{
    /// <summary>Upload runs: scope <c>ingest</c>.</summary>
    public const string Ingest = "Ingest";

    /// <summary>Read resources: scope <c>read</c> or <c>triage</c>.</summary>
    public const string Read = "Read";

    /// <summary>Triage and create projects: scope <c>triage</c>.</summary>
    public const string Triage = "Triage";

    /// <summary>Read-only Blazor dashboard: cookie scheme with scope <c>read</c> or <c>triage</c>.</summary>
    public const string Dashboard = "Dashboard";

    /// <summary>Registers the API-key scheme and the three scope policies.</summary>
    public static IServiceCollection AddApiKeyAuth(this IServiceCollection services)
    {
        services.AddAuthentication(ApiKeyAuthenticationHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(ApiKeyAuthenticationHandler.SchemeName, null);
        services.AddAuthorizationBuilder()
            .AddPolicy(Ingest, policy => Require(policy, "ingest"))
            .AddPolicy(Read, policy => Require(policy, "read", "triage"))
            .AddPolicy(Triage, policy => Require(policy, "triage"));
        return services;
    }

    private static void Require(AuthorizationPolicyBuilder policy, params string[] scopes) => policy
        .AddAuthenticationSchemes(ApiKeyAuthenticationHandler.SchemeName)
        .RequireAuthenticatedUser()
        .RequireClaim(ApiKeyAuthenticationHandler.ScopeClaim, scopes);
}
