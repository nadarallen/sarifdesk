using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using SarifDesk.Core.Findings;
using SarifDesk.Core.Keys;
using SarifDesk.Data;
using SarifDesk.Data.Entities;
using SarifDesk.Web.Tests.Infrastructure;
using Xunit;

namespace SarifDesk.Web.Tests.Dashboard;

public sealed partial class ProjectPagesTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static async Task<HttpClient> CreateLoggedInClientAsync(SarifDeskFactory factory)
    {
        var key = await factory.CreateKeyAsync(KeyScope.Read);
        var client = factory.CreateClient(new()
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });

        var loginPage = await client.GetAsync("/login", TestContext.Current.CancellationToken);
        var html = await loginPage.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var tokenMatch = AntiforgeryTokenRegex().Match(html);
        Assert.True(tokenMatch.Success);
        var token = WebUtility.HtmlDecode(tokenMatch.Groups[1].Value);

        using var post = new HttpRequestMessage(HttpMethod.Post, "/session/login")
        {
            Content = new FormUrlEncodedContent([
                new("key", key),
                new("__RequestVerificationToken", token),
            ]),
        };
        if (loginPage.Headers.TryGetValues("Set-Cookie", out var cookies))
        {
            foreach (var c in cookies)
            {
                post.Headers.Add("Cookie", c.Split(';', 2)[0]);
            }
        }

        var loginResponse = await client.SendAsync(post, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Redirect, loginResponse.StatusCode);
        return client;
    }

    private static async Task SeedFindingAsync(
        SarifDeskFactory factory,
        string slug,
        string name,
        FindingStatus status,
        string ruleId = "RULE-001")
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SarifDeskDbContext>();
        var now = DateTimeOffset.UtcNow;
        var project = db.Projects.FirstOrDefault(p => p.Slug == slug);
        if (project is null)
        {
            project = new Project { Id = Guid.CreateVersion7(now), Slug = slug, Name = name, CreatedAt = now };
            db.Projects.Add(project);
        }

        var apiKey = db.ApiKeys.FirstOrDefault();
        if (apiKey is null)
        {
            apiKey = new ApiKey
            {
                Id = Guid.CreateVersion7(now),
                Name = "test-seed",
                KeyId = "sd_test",
                SecretSha256 = new byte[32],
                Scopes = ["read", "triage"],
                CreatedAt = now,
            };
            db.ApiKeys.Add(apiKey);
        }

        var run = new Run
        {
            Id = Guid.CreateVersion7(now),
            ProjectId = project.Id,
            ToolName = "sarif-tool",
            ContentSha256 = new string('0', 64),
            UploadedByKeyId = apiKey.Id,
            CreatedAt = now,
        };
        db.Runs.Add(run);

        db.Findings.Add(new Finding
        {
            Id = Guid.CreateVersion7(now),
            ProjectId = project.Id,
            ToolName = "sarif-tool",
            RuleId = ruleId,
            Title = $"Finding {ruleId}",
            Level = Level.Error,
            Status = status,
            Triage = TriageState.Untriaged,
            LatestMessage = "Test message",
            Fingerprint = $"{slug}-{ruleId}-{Guid.NewGuid():N}",
            FirstSeenAt = now,
            LastSeenAt = now,
            FirstSeenRunId = run.Id,
            LastSeenRunId = run.Id,
        });

        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Projects_ListsSeededProjectsWithCounts()
    {
        await using var factory = new SarifDeskFactory(postgres.ConnectionString);
        await SeedFindingAsync(factory, "proj-alpha", "Alpha Project", FindingStatus.New);
        await SeedFindingAsync(factory, "proj-alpha", "Alpha Project", FindingStatus.Open);
        using var client = await CreateLoggedInClientAsync(factory);

        var response = await client.GetAsync("/", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("Alpha Project", html, StringComparison.Ordinal);
        Assert.Contains("/projects/proj-alpha", html, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Project_FilterStatusNew_OnlyNewRows()
    {
        await using var factory = new SarifDeskFactory(postgres.ConnectionString);
        await SeedFindingAsync(factory, "proj-filter", "Filter Project", FindingStatus.New, ruleId: "RULE-NEW");
        await SeedFindingAsync(factory, "proj-filter", "Filter Project", FindingStatus.Fixed, ruleId: "RULE-FIXED");
        using var client = await CreateLoggedInClientAsync(factory);

        var response = await client.GetAsync("/projects/proj-filter?status=New", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("RULE-NEW", html, StringComparison.Ordinal);
        Assert.DoesNotContain("RULE-FIXED", html, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Project_PageBeyondEnd_ShowsEmptyState()
    {
        await using var factory = new SarifDeskFactory(postgres.ConnectionString);
        await SeedFindingAsync(factory, "proj-page", "Page Project", FindingStatus.Open);
        using var client = await CreateLoggedInClientAsync(factory);

        var response = await client.GetAsync("/projects/proj-page?page=999", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("No findings on page 999", html, StringComparison.Ordinal);
        Assert.Contains("Back to first page", html, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Project_UnknownSlug_Returns404Page()
    {
        await using var factory = new SarifDeskFactory(postgres.ConnectionString);
        using var client = await CreateLoggedInClientAsync(factory);

        var response = await client.GetAsync("/projects/does-not-exist", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("Project not found", html, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Projects_Empty_ShowsCurlExample()
    {
        await using var factory = new SarifDeskFactory(postgres.ConnectionString);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SarifDeskDbContext>();
            db.Projects.RemoveRange(db.Projects);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
        using var client = await CreateLoggedInClientAsync(factory);

        var response = await client.GetAsync("/", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("No projects yet", html, StringComparison.Ordinal);
        Assert.Contains("curl -X POST", html, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Project_RendersBreadcrumbAndCountLinks()
    {
        await using var factory = new SarifDeskFactory(postgres.ConnectionString);
        await SeedFindingAsync(factory, "proj-bc", "Breadcrumb Project", FindingStatus.New);
        using var client = await CreateLoggedInClientAsync(factory);

        var response = await client.GetAsync("/projects/proj-bc", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("aria-label=\"Breadcrumb\"", html, StringComparison.Ordinal);
        Assert.Contains("/projects/proj-bc?status=New", html, StringComparison.Ordinal);
        Assert.Contains("/projects/proj-bc?status=Open", html, StringComparison.Ordinal);
        Assert.Contains("/projects/proj-bc?status=Regressed", html, StringComparison.Ordinal);
        Assert.Contains("/projects/proj-bc?status=Fixed", html, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Project_NoFilterMatch_ShowsActiveFiltersAndClearLink()
    {
        await using var factory = new SarifDeskFactory(postgres.ConnectionString);
        await SeedFindingAsync(factory, "proj-nomatch", "NoMatch Project", FindingStatus.New);
        using var client = await CreateLoggedInClientAsync(factory);

        var response = await client.GetAsync("/projects/proj-nomatch?status=Fixed&q=missing", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("No findings match the active filters", html, StringComparison.Ordinal);
        Assert.Contains("status=Fixed", html, StringComparison.Ordinal);
        Assert.Contains("Clear filters", html, StringComparison.Ordinal);
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex AntiforgeryTokenRegex();
}
