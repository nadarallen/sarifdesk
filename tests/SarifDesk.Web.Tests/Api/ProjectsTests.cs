using System.Net;
using System.Net.Http.Json;
using System.Text;
using SarifDesk.Core.Keys;
using SarifDesk.Web.Tests.Infrastructure;
using Xunit;

namespace SarifDesk.Web.Tests.Api;

[Collection(PostgresGroup.Name)]
[Trait("Category", "Integration")]
public sealed class ProjectsTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly SarifDeskFactory _factory = new(postgres.ConnectionString);
    private HttpClient _client = null!;

    public async ValueTask InitializeAsync()
    {
        await postgres.ResetAsync();
        _client = await _factory.CreateClientAsync(KeyScope.Triage);
    }

    public async ValueTask DisposeAsync() => await _factory.DisposeAsync();

    [Fact]
    public async Task Create_Valid_Returns201WithLocation()
    {
        using var response = await _client.PostAsJsonAsync("/api/v1/projects", new { slug = "demo-shop", name = "Demo Shop" }, Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("/api/v1/projects/demo-shop", response.Headers.Location?.OriginalString);
        var body = await response.ReadNodeAsync();
        Assert.Equal("demo-shop", (string?)body["slug"]);
        Assert.Equal("Demo Shop", (string?)body["name"]);
        Assert.Equal("2026-01-05T09:00:00Z", (string?)body["createdAt"]);
        Assert.Equal(7, Guid.Parse((string)body["id"]!).Version);

        using var get = await _client.GetAsync("/api/v1/projects/demo-shop", Ct);
        var summary = await get.ReadNodeAsync();
        Assert.Equal(0, (int)summary["openCount"]!);
        Assert.Empty(summary["tools"]!.AsArray());
        Assert.Null(summary["lastRunAt"]);
    }

    [Fact]
    public async Task Create_DuplicateSlug_Returns409()
    {
        var body = new { slug = "demo-shop", name = "Demo Shop" };
        await _client.PostAsJsonAsync("/api/v1/projects", body, Ct);

        using var response = await _client.PostAsJsonAsync("/api/v1/projects", body, Ct);

        await response.AssertProblemAsync(HttpStatusCode.Conflict, "conflict");
    }

    [Theory]
    [InlineData("A")]
    [InlineData("-x")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    [InlineData("a_b")]
    public async Task Create_BadSlug_Returns400WithErrors(string slug)
    {
        using var response = await _client.PostAsJsonAsync("/api/v1/projects", new { slug, name = "Demo" }, Ct);

        var problem = await response.AssertProblemAsync(HttpStatusCode.BadRequest, "validation-failed");
        Assert.NotNull(problem["errors"]!["slug"]);
    }

    [Theory]
    [InlineData("""{"slug":"demo"}""")]
    [InlineData("""{"slug":"demo","name":""}""")]
    [InlineData("""{"slug":"demo","name":"   "}""")]
    [InlineData("""{"slug":"demo","name":"a\u202eb"}""")]
    [InlineData("""{"slug":"demo","name":"a\u0000b"}""")]
    [InlineData("""{"slug":""")]
    [InlineData("null")]
    public async Task Create_BadBody_Returns400(string json)
    {
        using var content = new StringContent(json, Encoding.UTF8, "application/json");

        using var response = await _client.PostAsync("/api/v1/projects", content, Ct);

        await response.AssertProblemAsync(HttpStatusCode.BadRequest, "validation-failed");
    }

    [Fact]
    public async Task Create_ReadKey_Returns403()
    {
        using var client = await _factory.CreateClientAsync(KeyScope.Read);

        using var response = await client.PostAsJsonAsync("/api/v1/projects", new { slug = "demo", name = "Demo" }, Ct);

        await response.AssertProblemAsync(HttpStatusCode.Forbidden, "forbidden");
    }

    [Fact]
    public async Task List_OrderedBySlug_Paginated()
    {
        foreach (var slug in new[] { "charlie", "alpha", "bravo" })
        {
            await _client.PostAsJsonAsync("/api/v1/projects", new { slug, name = slug }, Ct);
        }

        using var response = await _client.GetAsync("/api/v1/projects?page=2&pageSize=2", Ct);

        var body = await response.ReadNodeAsync();
        Assert.Equal(2, (int)body["page"]!);
        Assert.Equal(2, (int)body["pageSize"]!);
        Assert.Equal(3, (int)body["total"]!);
        Assert.Equal("charlie", (string?)Assert.Single(body["items"]!.AsArray())!["slug"]);

        var first = await (await _client.GetAsync("/api/v1/projects", Ct)).ReadNodeAsync();
        Assert.Equal(50, (int)first["pageSize"]!);
        Assert.Equal(["alpha", "bravo", "charlie"], first["items"]!.AsArray().Select(i => (string)i!["slug"]!));
    }

    [Theory]
    [InlineData("page=0")]
    [InlineData("page=x")]
    [InlineData("pageSize=201")]
    [InlineData("pageSize=-1")]
    public async Task List_BadPaging_Returns400(string query)
    {
        using var response = await _client.GetAsync("/api/v1/projects?" + query, Ct);

        var problem = await response.AssertProblemAsync(HttpStatusCode.BadRequest, "validation-failed");
        Assert.NotNull(problem["errors"]);
    }

    [Fact]
    public async Task Get_Unknown_Returns404()
    {
        using var response = await _client.GetAsync("/api/v1/projects/nope", Ct);

        await response.AssertProblemAsync(HttpStatusCode.NotFound, "not-found");
    }
}
