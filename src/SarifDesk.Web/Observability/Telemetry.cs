using System.Diagnostics;
using System.Diagnostics.Metrics;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace SarifDesk.Web.Observability;

/// <summary>
/// Central OpenTelemetry activity source, meter, and host builder registration.
/// </summary>
public static class Telemetry
{
    /// <summary>
    /// Instrumentation name used for SarifDesk traces and metrics.
    /// </summary>
    public const string ServiceName = "SarifDesk";

    /// <summary>
    /// ActivitySource for sarifdesk parsing and ingestion spans.
    /// </summary>
    public static readonly ActivitySource ActivitySource = new(ServiceName);

    /// <summary>
    /// Meter for sarifdesk ingestion counters and duration histograms.
    /// </summary>
    public static readonly Meter Meter = new(ServiceName);

    /// <summary>
    /// Registers OpenTelemetry tracing, metrics, and logging, enabling OTLP export only when configured.
    /// </summary>
    public static WebApplicationBuilder AddSarifDeskTelemetry(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var hasOtlp = !string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]);

        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(ServiceName))
            .WithTracing(tracing =>
            {
                tracing
                    .AddSource(ServiceName)
                    .AddAspNetCoreInstrumentation();

                if (hasOtlp)
                {
                    tracing.AddOtlpExporter();
                }
            })
            .WithMetrics(metrics =>
            {
                metrics
                    .AddMeter(ServiceName)
                    .AddAspNetCoreInstrumentation();

                if (hasOtlp)
                {
                    metrics.AddOtlpExporter();
                }
            })
            .WithLogging(logging =>
            {
                if (hasOtlp)
                {
                    logging.AddOtlpExporter();
                }
            });

        return builder;
    }
}
