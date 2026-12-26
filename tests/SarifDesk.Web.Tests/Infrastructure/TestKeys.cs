using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using SarifDesk.Core.Keys;
using SarifDesk.Web.Application;
using Xunit;

namespace SarifDesk.Web.Tests.Infrastructure;

public static class TestKeys
{
    public static async Task<string> CreateKeyAsync(this SarifDeskFactory factory, KeyScope scopes)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<KeyService>()
            .CreateAsync("test", scopes, TestContext.Current.CancellationToken);
    }

    public static HttpClient CreateClientWithKey(this SarifDeskFactory factory, string key)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
        return client;
    }

    public static async Task<HttpClient> CreateClientAsync(this SarifDeskFactory factory, KeyScope scopes) =>
        factory.CreateClientWithKey(await factory.CreateKeyAsync(scopes));

    public static async Task<string> CreateProjectAsync(this SarifDeskFactory factory, string slug, string? name = null)
    {
        var key = await factory.CreateKeyAsync(KeyScope.Read | KeyScope.Ingest | KeyScope.Triage);
        using var api = factory.CreateClientWithKey(key);
        using var response = await api.PostAsJsonAsync(
            "/api/v1/projects",
            new { slug, name = name ?? slug },
            TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        return key;
    }
}
