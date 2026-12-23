using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SarifDesk.Core.Keys;
using SarifDesk.Web.Tests.Infrastructure;
using Xunit;

namespace SarifDesk.Web.Tests.Auth;

[Collection(PostgresGroup.Name)]
[Trait("Category", "Integration")]
public sealed class AuthFailureLimitTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string AddressHeader = "X-Test-Address";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly SarifDeskFactory _factory = new(
        postgres.ConnectionString,
        new Dictionary<string, string> { ["SarifDesk:RateLimits:AuthFailuresPerMinute"] = "3" });

    public async ValueTask InitializeAsync() => await postgres.ResetAsync();

    public async ValueTask DisposeAsync() => await _factory.DisposeAsync();

    [Fact]
    public async Task Failed401_OverLimit_Returns429BeforeAnyKeyLookup()
    {
        var valid = await _factory.CreateKeyAsync(KeyScope.Read);
        using var guesser = _factory.CreateClientWithKey(ApiKeyFormat.Generate().FullKey);
        for (var i = 0; i < 3; i++)
        {
            using var failed = await guesser.GetAsync("/api/v1/projects", Ct);
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        using var blocked = await guesser.GetAsync("/api/v1/projects", Ct);
        await blocked.AssertProblemAsync(HttpStatusCode.TooManyRequests, "rate-limited");
        Assert.InRange(blocked.Headers.RetryAfter!.Delta!.Value.TotalSeconds, 1, 60);

        // Even a good key from the same address is refused, and was never looked up.
        using var good = _factory.CreateClientWithKey(valid);
        using var alsoBlocked = await good.GetAsync("/api/v1/projects", Ct);
        Assert.Equal(HttpStatusCode.TooManyRequests, alsoBlocked.StatusCode);
        await using var db = postgres.CreateContext();
        Assert.Null((await db.ApiKeys.SingleAsync(Ct)).LastUsedAt);

        // Only the API is affected.
        Assert.Equal(HttpStatusCode.OK, (await good.GetAsync("/health/live", Ct)).StatusCode);
    }

    [Fact]
    public async Task Failed403_CountsTowardsTheSameLimit()
    {
        using var ingestOnly = await _factory.CreateClientAsync(KeyScope.Ingest);
        for (var i = 0; i < 3; i++)
        {
            using var failed = await ingestOnly.GetAsync("/api/v1/projects", Ct);
            Assert.Equal(HttpStatusCode.Forbidden, failed.StatusCode);
        }

        using var blocked = await ingestOnly.GetAsync("/api/v1/projects", Ct);

        await blocked.AssertProblemAsync(HttpStatusCode.TooManyRequests, "rate-limited");
    }

    [Fact]
    public async Task SuccessfulRequests_AreNotCounted_AndClientsAreSeparate()
    {
        var key = await _factory.CreateKeyAsync(KeyScope.Read);
        using var factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IStartupFilter, AddressFromHeader>()));
        using var client = factory.CreateClient();

        async Task<HttpStatusCode> SendAsync(string address, string bearer)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/projects");
            request.Headers.Add(AddressHeader, address);
            request.Headers.Authorization = new("Bearer", bearer);
            using var response = await client.SendAsync(request, Ct);
            return response.StatusCode;
        }

        for (var i = 0; i < 6; i++)
        {
            Assert.Equal(HttpStatusCode.OK, await SendAsync("192.0.2.1", key));
        }

        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, await SendAsync("192.0.2.2", "nonsense"));
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, await SendAsync("192.0.2.2", "nonsense"));
        Assert.Equal(HttpStatusCode.OK, await SendAsync("192.0.2.1", key));
    }

    // The test server has no network, so the client address is supplied by the test.
    private sealed class AddressFromHeader : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, rest) =>
            {
                context.Connection.RemoteIpAddress = IPAddress.Parse(context.Request.Headers[AddressHeader].ToString());
                return rest(context);
            });
            next(app);
        };
    }
}
