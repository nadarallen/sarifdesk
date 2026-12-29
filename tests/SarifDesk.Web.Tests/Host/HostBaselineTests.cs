using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Xunit;

namespace SarifDesk.Web.Tests.Host;

public sealed class HostBaselineTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private const string ExpectedCsp =
        "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";

    [Fact]
    public async Task SecurityHeaders_AnyResponse_HasCspNosniffReferrer()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health/live", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(ExpectedCsp, response.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
    }

    [Fact]
    public async Task UnhandledException_Production_ReturnsProblemWithoutStackTrace()
    {
        using var prodFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(Environments.Production);
            builder.ConfigureServices(services =>
                services.AddSingleton<IStartupFilter, ThrowingEndpointStartupFilter>());
        });

        using var client = prodFactory.CreateClient();
        using var response = await client.GetAsync("/test/throw", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(ExpectedCsp, response.Headers.GetValues("Content-Security-Policy").Single());

        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain("sensitive-internal-detail", body, StringComparison.Ordinal);
        Assert.DoesNotContain("InvalidOperationException", body, StringComparison.Ordinal);
        Assert.DoesNotContain("StackTrace", body, StringComparison.OrdinalIgnoreCase);

        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        Assert.Equal("https://sarifdesk.dev/problems/internal", root.GetProperty("type").GetString());
        Assert.True(root.TryGetProperty("traceId", out var traceId) && !string.IsNullOrWhiteSpace(traceId.GetString()));
    }

    [Fact]
    public async Task Problem_HasTypeUriAndTraceId()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/does-not-exist", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        Assert.Equal("https://sarifdesk.dev/problems/not-found", root.GetProperty("type").GetString());
        Assert.Equal(404, root.GetProperty("status").GetInt32());
        Assert.True(root.TryGetProperty("traceId", out var traceId) && !string.IsNullOrWhiteSpace(traceId.GetString()));
    }

    [Fact]
    public void Telemetry_ReportsTheServiceName()
    {
        BaseProvider[] providers =
        [
            factory.Services.GetRequiredService<TracerProvider>(),
            factory.Services.GetRequiredService<MeterProvider>(),
        ];

        Assert.All(providers, provider => Assert.Contains(
            new KeyValuePair<string, object>("service.name", "SarifDesk"),
            provider.GetResource().Attributes));
    }

    [Fact]
    public void Telemetry_NoOtlpEndpoint_DoesNotRegisterExporter()
    {
        using var noOtlpFactory = factory.WithWebHostBuilder(builder =>
            builder.UseSetting("OTEL_EXPORTER_OTLP_ENDPOINT", string.Empty));

        // Ensure host is built and TracerProvider/MeterProvider are resolved without OTLP exporter.
        var tracerProvider = noOtlpFactory.Services.GetRequiredService<TracerProvider>();
        var meterProvider = noOtlpFactory.Services.GetRequiredService<MeterProvider>();
        Assert.NotNull(tracerProvider);
        Assert.NotNull(meterProvider);

        Assert.Empty(noOtlpFactory.Services.GetServices<IConfigureOptions<OtlpExporterOptions>>());
        Assert.Empty(noOtlpFactory.Services.GetServices<BaseExporter<Activity>>());
    }

    [Fact]
    public async Task ServerHeader_IsAbsent()
    {
        var kestrelOptions = factory.Services.GetRequiredService<IOptions<KestrelServerOptions>>();
        Assert.False(kestrelOptions.Value.AddServerHeader);

        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/health/live", TestContext.Current.CancellationToken);

        Assert.False(response.Headers.Contains("Server"));
    }

    private sealed class ThrowingEndpointStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            next(app);
            app.Map("/test/throw", branch =>
                branch.Run(_ => throw new InvalidOperationException("sensitive-internal-detail")));
        };
    }
}
