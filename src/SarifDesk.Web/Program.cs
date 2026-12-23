using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using SarifDesk.Data;
using SarifDesk.Web;
using SarifDesk.Web.Api;
using SarifDesk.Web.Observability;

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
builder.AddSarifDeskTelemetry();

var app = builder.Build();

app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseExceptionHandler();
app.UseStatusCodePages();

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });

app.Run();

/// <summary>
/// Entry point marker for integration tests using WebApplicationFactory.
/// </summary>
public partial class Program;
