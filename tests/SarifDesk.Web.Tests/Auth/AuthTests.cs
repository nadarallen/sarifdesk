using System.Collections.Concurrent;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SarifDesk.Core.Keys;
using SarifDesk.Web.Application;
using SarifDesk.Web.Auth;
using SarifDesk.Web.Tests.Infrastructure;
using Xunit;

namespace SarifDesk.Web.Tests.Auth;

[Collection(PostgresGroup.Name)]
[Trait("Category", "Integration")]
public sealed class AuthTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly SarifDeskFactory _factory = new(postgres.ConnectionString);

    public async ValueTask InitializeAsync() => await postgres.ResetAsync();

    public async ValueTask DisposeAsync() => await _factory.DisposeAsync();

    [Fact]
    public async Task NoHeader_Returns401()
    {
        using var client = Probe().CreateClient();

        using var response = await client.GetAsync("/api/probe/read", Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("problems/unauthenticated", await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task MalformedKey_Returns401SameBody()
    {
        using var probe = Probe();
        var valid = await _factory.CreateKeyAsync(KeyScope.Read);
        var unknown = ApiKeyFormat.Generate().FullKey;
        var wrongSecret = valid[..13] + unknown[13..];

        var bodies = new List<string>();
        foreach (var header in new[] { null, "Bearer nonsense", "Basic abc", "Bearer " + unknown, "Bearer " + wrongSecret })
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/probe/read");
            if (header is not null)
            {
                request.Headers.TryAddWithoutValidation("Authorization", header);
            }

            using var client = probe.CreateClient();
            using var response = await client.SendAsync(request, Ct);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

            var body = JsonNode.Parse(await response.Content.ReadAsStringAsync(Ct))!.AsObject();
            body.Remove("traceId");
            bodies.Add(body.ToJsonString());
        }

        Assert.Single(bodies.Distinct());
    }

    [Fact]
    public async Task RevokedKey_Returns401()
    {
        var key = await _factory.CreateKeyAsync(KeyScope.Read);
        using var probe = Probe();
        using var client = Client(probe, key);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/probe/read", Ct)).StatusCode);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            Assert.True(await scope.ServiceProvider.GetRequiredService<KeyService>().RevokeAsync(key.Split('_')[1], Ct));
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/probe/read", Ct)).StatusCode);
    }

    [Fact]
    public async Task IngestKeyOnReadRoute_Returns403()
    {
        using var probe = Probe();
        using var client = Client(probe, await _factory.CreateKeyAsync(KeyScope.Ingest));

        using var response = await client.GetAsync("/api/probe/read", Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains("problems/forbidden", await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(KeyScope.Read, "ingest", HttpStatusCode.Forbidden)]
    [InlineData(KeyScope.Read, "triage", HttpStatusCode.Forbidden)]
    [InlineData(KeyScope.Triage, "ingest", HttpStatusCode.Forbidden)]
    [InlineData(KeyScope.Ingest, "triage", HttpStatusCode.Forbidden)]
    [InlineData(KeyScope.Ingest, "ingest", HttpStatusCode.OK)]
    [InlineData(KeyScope.Triage, "triage", HttpStatusCode.OK)]
    public async Task Scope_Policy_Enforced(KeyScope scopes, string route, HttpStatusCode expected)
    {
        using var probe = Probe();
        using var client = Client(probe, await _factory.CreateKeyAsync(scopes));

        using var response = await client.GetAsync("/api/probe/" + route, Ct);

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task TriageKey_CanRead()
    {
        using var probe = Probe();
        using var client = Client(probe, await _factory.CreateKeyAsync(KeyScope.Triage));

        using var response = await client.GetAsync("/api/probe/read", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task LastUsedAt_UpdatedAtMostOncePerMinute()
    {
        using var probe = Probe();
        using var client = Client(probe, await _factory.CreateKeyAsync(KeyScope.Read));
        var start = _factory.Time.GetUtcNow();

        await client.GetAsync("/api/probe/read", Ct);
        _factory.Time.Advance(TimeSpan.FromSeconds(30));
        await client.GetAsync("/api/probe/read", Ct);
        Assert.Equal(start, await LastUsedAsync());

        _factory.Time.Advance(TimeSpan.FromSeconds(31));
        await client.GetAsync("/api/probe/read", Ct);
        Assert.Equal(start.AddSeconds(61), await LastUsedAsync());
    }

    [Fact]
    public async Task Logs_NeverContainAuthorizationHeader()
    {
        var logs = new CapturingProvider();
        var key = await _factory.CreateKeyAsync(KeyScope.Read);
        using var probe = Probe().WithWebHostBuilder(builder => builder.ConfigureLogging(logging =>
        {
            logging.AddProvider(logs);
            logging.AddFilter<CapturingProvider>(null, LogLevel.Trace);
        }));
        var secret = key[13..];

        using var ok = Client(probe, key);
        await ok.GetAsync("/api/probe/read", Ct);
        await ok.GetAsync("/api/probe/triage", Ct);
        using var bad = Client(probe, key[..^1] + (key[^1] == 'A' ? 'E' : 'A'));
        await bad.GetAsync("/api/probe/read", Ct);

        Assert.NotEmpty(logs.Entries);
        Assert.DoesNotContain(logs.Entries, entry => entry.Contains(secret[..^1], StringComparison.Ordinal));
        Assert.DoesNotContain(logs.Entries, entry => entry.Contains("Bearer sdk_", StringComparison.Ordinal));
    }

    private static HttpClient Client(WebApplicationFactory<Program> probe, string key)
    {
        var client = probe.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", key);
        return client;
    }

    private async Task<DateTimeOffset?> LastUsedAsync()
    {
        await using var db = postgres.CreateContext();
        return (await db.ApiKeys.AsNoTracking().SingleAsync(Ct)).LastUsedAt;
    }

    /// <summary>Adds one route per policy so scope rules are tested apart from any real endpoint.</summary>
    private WebApplicationFactory<Program> Probe() => _factory.WithWebHostBuilder(builder =>
        builder.ConfigureServices(services => services.AddSingleton<IStartupFilter, ProbeRoutes>()));

    private sealed class ProbeRoutes : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            next(app);
            app.UseRouting();
            app.UseAuthorization();
            app.UseEndpoints(endpoints =>
            {
                endpoints.MapGet("/api/probe/ingest", () => "ok").RequireAuthorization(ScopePolicies.Ingest);
                endpoints.MapGet("/api/probe/read", () => "ok").RequireAuthorization(ScopePolicies.Read);
                endpoints.MapGet("/api/probe/triage", () => "ok").RequireAuthorization(ScopePolicies.Triage);
            });
        };
    }

    private sealed class CapturingProvider : ILoggerProvider
    {
        public ConcurrentQueue<string> Entries { get; } = new();

        public ILogger CreateLogger(string categoryName) => new Capture(Entries);

        public void Dispose()
        {
        }

        private sealed class Capture(ConcurrentQueue<string> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull
            {
                entries.Enqueue(state.ToString() ?? string.Empty);
                return null;
            }

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                var values = state is IEnumerable<KeyValuePair<string, object?>> pairs
                    ? string.Join(';', pairs.Select(p => $"{p.Key}={p.Value}"))
                    : string.Empty;
                entries.Enqueue($"{formatter(state, exception)} {values} {exception}");
            }
        }
    }
}
