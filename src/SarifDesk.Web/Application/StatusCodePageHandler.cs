using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Components.Endpoints;
using Microsoft.AspNetCore.Diagnostics;

namespace SarifDesk.Web.Application;

/// <summary>
/// Renders HTML error pages for browser/Razor endpoints and ProblemDetails JSON for APIs.
/// </summary>
public static class StatusCodePageHandler
{
    private const string NotFoundMessageKey = "SarifDesk.NotFoundMessage";

    /// <summary>
    /// Marks the current response as 404 Not Found with a fixed, safe message for the HTML status page.
    /// </summary>
    public static void SetNotFound(HttpContext? httpContext, string message)
    {
        if (httpContext is null)
        {
            return;
        }

        httpContext.Response.StatusCode = StatusCodes.Status404NotFound;
        httpContext.Items[NotFoundMessageKey] = message;
    }

    /// <summary>
    /// Writes an HTML status page for Razor/HTML requests or a ProblemDetails JSON response otherwise.
    /// </summary>
    public static async Task HandleAsync(StatusCodeContext statusContext)
    {
        var http = statusContext.HttpContext;
        if (!string.IsNullOrEmpty(http.Response.ContentType))
        {
            return;
        }

        var isApiOrHealth = http.Request.Path.StartsWithSegments("/api")
            || http.Request.Path.StartsWithSegments("/health");
        var acceptsHtml = http.Request.Headers.Accept.Any(
            static v => v is not null && v.Contains("text/html", StringComparison.OrdinalIgnoreCase));
        var isRazorComponent = http.GetEndpoint()?.Metadata.GetMetadata<ComponentTypeMetadata>() is not null;

        if (isApiOrHealth || (!acceptsHtml && !isRazorComponent))
        {
            await Results.Problem(statusCode: http.Response.StatusCode).ExecuteAsync(http);
            return;
        }

        http.Response.ContentType = "text/html; charset=utf-8";
        var code = http.Response.StatusCode;
        var title = code switch
        {
            StatusCodes.Status404NotFound => "Not found",
            StatusCodes.Status429TooManyRequests => "Too many requests",
            _ => "Error",
        };

        var messageHtml = string.Empty;
        if (code == StatusCodes.Status404NotFound
            && http.Items.TryGetValue(NotFoundMessageKey, out var rawMessage)
            && rawMessage is string message
            && !string.IsNullOrWhiteSpace(message))
        {
            messageHtml = $"<p>{HtmlEncoder.Default.Encode(message)}</p>";
        }

        await http.Response.WriteAsync(
            $"<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\" /><meta name=\"viewport\" content=\"width=device-width, initial-scale=1.0\" /><title>{code} {title} — sarifdesk</title><link rel=\"stylesheet\" href=\"/app.css\" /></head><body><header class=\"site-header\"><div class=\"header-inner\"><a class=\"site-title\" href=\"/\"><svg class=\"site-mark\" width=\"20\" height=\"20\" viewBox=\"0 0 20 20\" aria-hidden=\"true\"><rect x=\"2\" y=\"2\" width=\"7\" height=\"7\" rx=\"1.5\" fill=\"currentColor\" /><rect x=\"11\" y=\"2\" width=\"7\" height=\"7\" rx=\"1.5\" fill=\"currentColor\" opacity=\"0.45\" /><rect x=\"2\" y=\"11\" width=\"7\" height=\"7\" rx=\"1.5\" fill=\"currentColor\" opacity=\"0.45\" /><rect x=\"11\" y=\"11\" width=\"7\" height=\"7\" rx=\"1.5\" fill=\"currentColor\" /></svg><span>sarifdesk</span></a></div></header><main id=\"main\" class=\"container\"><div class=\"empty-state\"><h1>{code} {title}</h1>{messageHtml}<p><a class=\"btn btn-secondary\" href=\"/\">Back to projects</a></p></div></main></body></html>");
    }
}
