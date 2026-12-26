using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SarifDesk.Core.Findings;
using SarifDesk.Data;
using SarifDesk.Web;
using SarifDesk.Web.Api;
using SarifDesk.Web.Application;
using SarifDesk.Web.Auth;
using SarifDesk.Web.Cli;
using SarifDesk.Web.Components;
using SarifDesk.Web.Observability;

if (AdminCommands.IsAdminInvocation(args))
{
    return await AdminCommands.RunAsync(args);
}

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = Problems.Customize);
builder.Services.AddSarifDeskData();
builder.Services.AddHealthChecks()
    .AddDbContextCheck<SarifDeskDbContext>(
        tags: ["ready"],
        customTestQuery: async (db, ct) =>
            await db.Database.CanConnectAsync(ct) && !(await db.Database.GetPendingMigrationsAsync(ct)).Any());
builder.Services.AddApiKeyAuth();
builder.Services.AddDashboardAuth(builder.Environment);
builder.Services.AddRazorComponents();
builder.Services.AddSarifDeskRateLimiting();
builder.Services.AddSingleton<AuthFailureLimiter>();
builder.Services.AddValidation();

// Bad bodies become a plain 400 that the status-code pages turn into problem details, in every environment.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;

    // Level is lower case on the wire, as in SARIF; the other enums keep their C# names. First match wins.
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter<Level>(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});
builder.Services.AddScoped<KeyService>();
builder.Services.AddScoped<IngestService>();
builder.Services.AddScoped<FindingQueries>();
builder.Services.AddScoped<DiffService>();
builder.Services.AddScoped<TriageService>();
builder.Services.AddSarifDeskOpenApi();
builder.AddSarifDeskTelemetry();

var app = builder.Build();

app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseExceptionHandler();
app.UseStatusCodePages(async statusContext =>
{
    var http = statusContext.HttpContext;
    var acceptsHtml = !http.Request.Path.StartsWithSegments("/api")
        && http.Request.Headers.Accept.Any(static v => v is not null && v.Contains("text/html", StringComparison.OrdinalIgnoreCase));
    if (!acceptsHtml)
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
    await http.Response.WriteAsync(
        $"<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\" /><title>{code} {title}</title><link rel=\"stylesheet\" href=\"/app.css\" /></head><body><main class=\"container\"><h1>{code} {title}</h1><p><a href=\"/\">Back to dashboard</a></p></main></body></html>");
});
app.UseStaticFiles();
// Before authentication, so a blocked client causes no key lookup.
var authFailures = app.Services.GetRequiredService<AuthFailureLimiter>();
app.UseWhen(
    context => context.Request.Path.StartsWithSegments("/api"),
    branch => branch.Use(next => context => authFailures.InvokeAsync(context, next)));
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();
app.UseRateLimiter();
app.Use(next => context => JsonBodyLimit.EnforceAsync(context, next));
app.Use(async (context, next) =>
{
    if (!context.Request.Path.StartsWithSegments("/api")
        && !context.Request.Path.StartsWithSegments("/health")
        && !context.Request.Path.Equals("/app.css", StringComparison.OrdinalIgnoreCase))
    {
        context.Response.OnStarting(static state =>
        {
            ((HttpContext)state).Response.Headers.CacheControl = "no-store";
            return Task.CompletedTask;
        }, context);
    }

    await next();
});

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });

// Every API route can refuse the key or the rate; declaring it here puts it in the OpenAPI document.
var api = app.MapGroup("/api/v1")
    .RequireRateLimiting(RateLimiting.Api)
    .ProducesProblem(StatusCodes.Status401Unauthorized)
    .ProducesProblem(StatusCodes.Status403Forbidden)
    .ProducesProblem(StatusCodes.Status429TooManyRequests);
api.MapProjects();
api.MapRuns();
api.MapFindings();
app.MapOpenApi();

app.MapRazorComponents<App>();

app.MapPost("/session/login", async (
    [FromForm] string? key,
    [FromForm] string? returnUrl,
    KeyService keys,
    HttpContext httpContext) =>
{
    var validated = await keys.ValidateAsync(key, httpContext.RequestAborted);
    if (validated is null || !validated.Scopes.Any(s => s is "read" or "triage"))
    {
        return Results.Redirect("/login?error=1");
    }

    await httpContext.SignInAsync(CookieSetup.SchemeName, CookieSetup.CreatePrincipal(validated));
    return Results.Redirect(SanitizeReturnUrl(returnUrl));
})
.AllowAnonymous()
.RequireRateLimiting(RateLimiting.Login);

app.MapPost("/session/logout", async ([FromForm] string? __RequestVerificationToken, HttpContext httpContext) =>
{
    await httpContext.SignOutAsync(CookieSetup.SchemeName);
    return Results.Redirect("/login");
})
.AllowAnonymous();

await app.RunAsync();
return 0;

static string SanitizeReturnUrl(string? returnUrl)
{
    if (string.IsNullOrEmpty(returnUrl)
        || returnUrl[0] != '/'
        || (returnUrl.Length > 1 && (returnUrl[1] == '/' || returnUrl[1] == '\\'))
        || returnUrl.Any(char.IsControl)
        || returnUrl.StartsWith("/login", StringComparison.OrdinalIgnoreCase)
        || returnUrl.StartsWith("/session", StringComparison.OrdinalIgnoreCase))
    {
        return "/";
    }

    return returnUrl;
}

/// <summary>
/// Entry point marker for integration tests using WebApplicationFactory.
/// </summary>
public partial class Program;
