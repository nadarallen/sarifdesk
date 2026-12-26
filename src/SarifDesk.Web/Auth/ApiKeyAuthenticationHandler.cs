using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using SarifDesk.Web.Application;

namespace SarifDesk.Web.Auth;

/// <summary>
/// Authenticates <c>Authorization: Bearer sdk_&lt;keyId&gt;_&lt;secret&gt;</c> (ARCHITECTURE §7).
/// Every failure looks the same to the caller so keys cannot be probed.
/// </summary>
public sealed class ApiKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    KeyService keys)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    /// <summary>Authentication scheme name.</summary>
    public const string SchemeName = "ApiKey";

    /// <summary>Claim holding the public key identifier.</summary>
    public const string KeyIdClaim = "key_id";

    /// <summary>Claim holding the database identifier of the key.</summary>
    public const string KeyUidClaim = "key_uid";

    /// <summary>Claim type used once per granted scope.</summary>
    public const string ScopeClaim = "scope";

    /// <summary>Set on the request when a presented key was refused, whatever status the response ends up with.</summary>
    public const string RejectedKeyItem = "sarifdesk.rejected-key";

    private const string BearerPrefix = "Bearer ";

    /// <inheritdoc />
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        // Keys mean something only on the API. Elsewhere, reading one would be a database lookup
        // that the failed-authentication limiter (which covers /api) never sees.
        if (!Request.Path.StartsWithSegments("/api"))
        {
            return AuthenticateResult.NoResult();
        }

        var header = Request.Headers.Authorization.ToString();
        if (!header.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return AuthenticateResult.NoResult();
        }

        var validated = await keys.ValidateAsync(header[BearerPrefix.Length..], Context.RequestAborted);
        if (validated is null)
        {
            return Invalid();
        }

        var claims = validated.Scopes.Select(scope => new Claim(ScopeClaim, scope))
            .Append(new Claim(KeyIdClaim, validated.KeyId))
            .Append(new Claim(KeyUidClaim, validated.Id.ToString()));
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName));
        return AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName));
    }

    /// <inheritdoc />
    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.Headers.WWWAuthenticate = "Bearer";
        return Task.CompletedTask;
    }

    private AuthenticateResult Invalid()
    {
        Context.Items[RejectedKeyItem] = true;
        return AuthenticateResult.Fail("Invalid API key.");
    }
}
