namespace SarifDesk.Web;

/// <summary>
/// Appends mandatory security headers (CSP, nosniff, referrer policy) to every HTTP response.
/// </summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    private const string CspValue =
        "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";

    /// <summary>
    /// Registers response header injection before invoking the next middleware.
    /// </summary>
    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // Register in OnStarting so headers survive error-handler response resets.
        context.Response.OnStarting(static state =>
        {
            var headers = ((HttpContext)state).Response.Headers;
            headers["Content-Security-Policy"] = CspValue;
            headers["X-Content-Type-Options"] = "nosniff";
            headers["Referrer-Policy"] = "no-referrer";
            return Task.CompletedTask;
        }, context);

        return next(context);
    }
}
