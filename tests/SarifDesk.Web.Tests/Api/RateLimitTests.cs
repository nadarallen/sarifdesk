using System.Net;
using SarifDesk.Core.Keys;
using SarifDesk.Web.Tests.Infrastructure;
using Xunit;

namespace SarifDesk.Web.Tests.Api;

[Collection(PostgresGroup.Name)]
[Trait("Category", "Integration")]
public sealed class RateLimitTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly SarifDeskFactory _factory = new(
        postgres.ConnectionString,
        new Dictionary<string, string> { ["SarifDesk:RateLimits:ApiPerMinute"] = "120" });

    public async ValueTask InitializeAsync() => await postgres.ResetAsync();

    public async ValueTask DisposeAsync() => await _factory.DisposeAsync();

    [Fact]
    public async Task Api_121stRequestInWindow_Returns429WithRetryAfter()
    {
        using var client = await _factory.CreateClientAsync(KeyScope.Read);
        for (var i = 0; i < 120; i++)
        {
            using var allowed = await client.GetAsync("/api/v1/projects", Ct);
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        }

        using var response = await client.GetAsync("/api/v1/projects", Ct);

        await response.AssertProblemAsync(HttpStatusCode.TooManyRequests, "rate-limited");
        Assert.InRange(response.Headers.RetryAfter!.Delta!.Value.TotalSeconds, 1, 60);

        // The window is per key, and health checks are not limited.
        using var other = await _factory.CreateClientAsync(KeyScope.Read);
        Assert.Equal(HttpStatusCode.OK, (await other.GetAsync("/api/v1/projects", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live", Ct)).StatusCode);
    }

    [Fact]
    public async Task Api_BlankLimitSetting_UsesDefault()
    {
        await using var factory = new SarifDeskFactory(
            postgres.ConnectionString, new Dictionary<string, string> { ["SarifDesk:RateLimits:ApiPerMinute"] = "" });
        using var client = await factory.CreateClientAsync(KeyScope.Read);

        using var response = await client.GetAsync("/api/v1/projects", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
