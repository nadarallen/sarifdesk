using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using SarifDesk.Core.Findings;
using SarifDesk.Data;
using SarifDesk.Web;
using SarifDesk.Web.Api;
using SarifDesk.Web.Application;
using SarifDesk.Web.Auth;
using SarifDesk.Web.Cli;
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
app.UseStatusCodePages();
// Before authentication, so a blocked client causes no key lookup.
var authFailures = app.Services.GetRequiredService<AuthFailureLimiter>();
app.UseWhen(
    context => context.Request.Path.StartsWithSegments("/api"),
    branch => branch.Use(next => context => authFailures.InvokeAsync(context, next)));
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.Use(next => context => JsonBodyLimit.EnforceAsync(context, next));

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

await app.RunAsync();
return 0;

/// <summary>
/// Entry point marker for integration tests using WebApplicationFactory.
/// </summary>
public partial class Program;
