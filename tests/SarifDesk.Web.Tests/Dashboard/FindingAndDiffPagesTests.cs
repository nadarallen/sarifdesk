using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using SarifDesk.Core.Keys;
using SarifDesk.Web.Tests.Infrastructure;
using Xunit;

namespace SarifDesk.Web.Tests.Dashboard;

public sealed partial class FindingAndDiffPagesTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static async Task<HttpClient> CreateLoggedInClientAsync(SarifDeskFactory factory, string apiKey)
    {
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
                new("key", apiKey),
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

    private static async Task<Guid> GetFindingIdAsync(HttpClient api, string slug, Func<JsonNode, bool>? predicate = null)
    {
        var page = await api.GetFromJsonAsync<JsonObject>($"/api/v1/projects/{slug}/findings", TestContext.Current.CancellationToken);
        var items = page!["items"]!.AsArray();
        var match = predicate is null ? items[0]! : items.First(item => item is not null && predicate(item))!;
        return Guid.Parse(match["id"]!.GetValue<string>());
    }

    private static async Task<string> GetRunIdAsync(HttpResponseMessage uploadResponse)
    {
        var body = await uploadResponse.Content.ReadFromJsonAsync<JsonObject>(TestContext.Current.CancellationToken);
        return body!["runs"]![0]!["id"]!.GetValue<string>();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Finding_XssFixture_RendersEncoded()
    {
        await using var factory = new SarifDeskFactory(postgres.ConnectionString);
        var key = await factory.CreateProjectAsync("xss-proj");
        var api = factory.CreateClientWithKey(key);
        using var upload = await api.UploadAsync("xss-proj", Sarif.Fixture("hostile/markdown-xss.sarif"));
        upload.EnsureSuccessStatusCode();

        var findingId = await GetFindingIdAsync(api, "xss-proj");
        var client = await CreateLoggedInClientAsync(factory, key);
        var response = await client.GetAsync($"/findings/{findingId}", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("&lt;img", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<img src=x", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Finding_JavascriptHelpUri_NotALink()
    {
        await using var factory = new SarifDeskFactory(postgres.ConnectionString);
        var key = await factory.CreateProjectAsync("js-uri-proj");
        var api = factory.CreateClientWithKey(key);

        var bytes = Sarif.Log(Sarif.Run(
            "T",
            [Sarif.Result("R1", "fp1", "msg")],
            [new { id = "R1", helpUri = "javascript:alert(1)" }]));
        using var upload = await api.UploadAsync("js-uri-proj", bytes);
        upload.EnsureSuccessStatusCode();

        var findingId = await GetFindingIdAsync(api, "js-uri-proj");
        var client = await CreateLoggedInClientAsync(factory, key);
        var response = await client.GetAsync($"/findings/{findingId}", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("javascript:alert(1)", html, StringComparison.Ordinal);
        Assert.DoesNotContain("href=\"javascript:", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Finding_PathTraversalUri_RenderedAsTextOnly()
    {
        await using var factory = new SarifDeskFactory(postgres.ConnectionString);
        var key = await factory.CreateProjectAsync("path-proj");
        var api = factory.CreateClientWithKey(key);
        using var upload = await api.UploadAsync("path-proj", Sarif.Fixture("hostile/path-traversal.sarif"));
        upload.EnsureSuccessStatusCode();

        var findingId = await GetFindingIdAsync(api, "path-proj", item => item.ToJsonString().Contains("etc/passwd", StringComparison.Ordinal));
        var client = await CreateLoggedInClientAsync(factory, key);
        var response = await client.GetAsync($"/findings/{findingId}", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("etc/passwd", Regex.Replace(html, "<[^>]+>", string.Empty), StringComparison.Ordinal);
        Assert.DoesNotMatch("href=\"[^\"]*etc/passwd", html);
    }

    [Fact]
    public async Task PathLocation_HostileUri_RendersEncodedWithWbr()
    {
        var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
        await using var provider = services.BuildServiceProvider();
        await using var renderer = new Microsoft.AspNetCore.Components.Web.HtmlRenderer(provider, Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance);

        var html = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var parameters = Microsoft.AspNetCore.Components.ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(SarifDesk.Web.Components.Shared.PathLocation.Uri)] = "src/<script>alert(1)</script>/File.cs",
                [nameof(SarifDesk.Web.Components.Shared.PathLocation.Line)] = 42,
            });
            var output = await renderer.RenderComponentAsync<SarifDesk.Web.Components.Shared.PathLocation>(parameters);
            return output.ToHtmlString();
        });

        Assert.Contains("<wbr", html, StringComparison.Ordinal);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/<wbr>script&gt;", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<script>", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("File.cs:42", html, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Diff_DemoRuns_ShowsIntroducedAndFixed()
    {
        await using var factory = new SarifDeskFactory(postgres.ConnectionString);
        var key = await factory.CreateProjectAsync("diff-demo");
        var api = factory.CreateClientWithKey(key);

        using var up1 = await api.UploadAsync("diff-demo", Sarif.Fixture("demo/run1.sarif"));
        up1.EnsureSuccessStatusCode();
        var run1 = await GetRunIdAsync(up1);

        using var up2 = await api.UploadAsync("diff-demo", Sarif.Fixture("demo/run2.sarif"));
        up2.EnsureSuccessStatusCode();
        var run2 = await GetRunIdAsync(up2);

        var client = await CreateLoggedInClientAsync(factory, key);
        var response = await client.GetAsync($"/projects/diff-demo/diff?base={run1}&head={run2}", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("Introduced: 1", html, StringComparison.Ordinal);
        Assert.Contains("Fixed: 2", html, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Diff_NonComparable_ShowsMessage()
    {
        await using var factory = new SarifDeskFactory(postgres.ConnectionString);
        var key = await factory.CreateProjectAsync("diff-tools");
        var api = factory.CreateClientWithKey(key);

        using var up1 = await api.UploadAsync("diff-tools", Sarif.Log(Sarif.Run("ToolA", [Sarif.Result("R1", "fp1")])));
        up1.EnsureSuccessStatusCode();
        var run1 = await GetRunIdAsync(up1);

        using var up2 = await api.UploadAsync("diff-tools", Sarif.Log(Sarif.Run("ToolB", [Sarif.Result("R2", "fp2")])));
        up2.EnsureSuccessStatusCode();
        var run2 = await GetRunIdAsync(up2);

        var client = await CreateLoggedInClientAsync(factory, key);
        var response = await client.GetAsync($"/projects/diff-tools/diff?base={run1}&head={run2}", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("different tools", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Diff_OtherProjectRun_ShowsNotFoundAndNoLeak()
    {
        await using var factory = new SarifDeskFactory(postgres.ConnectionString);
        var keyA = await factory.CreateProjectAsync("diff-proj-a");
        var keyB = await factory.CreateProjectAsync("diff-proj-b");
        var apiA = factory.CreateClientWithKey(keyA);
        var apiB = factory.CreateClientWithKey(keyB);

        using var upA = await apiA.UploadAsync("diff-proj-a", Sarif.Log(Sarif.Run("ToolA", [Sarif.Result("RA", "fpA", "secret-proj-a-msg")])));
        upA.EnsureSuccessStatusCode();
        var runA = await GetRunIdAsync(upA);

        using var upB = await apiB.UploadAsync("diff-proj-b", Sarif.Log(Sarif.Run("ToolA", [Sarif.Result("RB", "fpB", "proj-b-msg")])));
        upB.EnsureSuccessStatusCode();
        var runB = await GetRunIdAsync(upB);

        var client = await CreateLoggedInClientAsync(factory, keyB);
        var response = await client.GetAsync($"/projects/diff-proj-b/diff?base={runA}&head={runB}", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("not found", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secret-proj-a-msg", html, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Diff_SameRun_ShowsEmptyDiff()
    {
        await using var factory = new SarifDeskFactory(postgres.ConnectionString);
        var key = await factory.CreateProjectAsync("diff-same");
        var api = factory.CreateClientWithKey(key);

        using var up = await api.UploadAsync("diff-same", Sarif.Fixture("demo/run1.sarif"));
        up.EnsureSuccessStatusCode();
        var runId = await GetRunIdAsync(up);

        var client = await CreateLoggedInClientAsync(factory, key);
        var response = await client.GetAsync($"/projects/diff-same/diff?base={runId}&head={runId}", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("Introduced: 0", html, StringComparison.Ordinal);
        Assert.Contains("Fixed: 0", html, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Diff_InvalidGuid_ShowsMessageWithOk()
    {
        await using var factory = new SarifDeskFactory(postgres.ConnectionString);
        var key = await factory.CreateProjectAsync("diff-bad-guid");

        var client = await CreateLoggedInClientAsync(factory, key);
        var response = await client.GetAsync("/projects/diff-bad-guid/diff?base=not-a-guid&head=also-bad", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("valid", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Finding_UnknownId_ReturnsNotFoundPage()
    {
        await using var factory = new SarifDeskFactory(postgres.ConnectionString);
        var key = await factory.CreateProjectAsync("finding-404");

        var client = await CreateLoggedInClientAsync(factory, key);
        var response = await client.GetAsync($"/findings/{Guid.NewGuid()}", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("class=\"site-mark\"", html, StringComparison.Ordinal);
        Assert.Contains("class=\"header-inner\"", html, StringComparison.Ordinal);
        Assert.Contains("class=\"container\"", html, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task AppCss_BreadcrumbSeparator_StaysWithPrecedingItem()
    {
        await using var factory = new SarifDeskFactory(postgres.ConnectionString);
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        var css = await client.GetStringAsync("/app.css", TestContext.Current.CancellationToken);

        Assert.Contains(".breadcrumb li:not(:last-child)::after", css, StringComparison.Ordinal);
        Assert.DoesNotContain(".breadcrumb li + li::before", css, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Finding_TwoRunsFiveSecondsApart_ShowsTwoDifferentTimesAndNeverSameRun()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new SarifDeskFactory(postgres.ConnectionString);
        var key = await factory.CreateProjectAsync("occ-5s-proj");
        var api = factory.CreateClientWithKey(key);

        var bytes1 = Sarif.Log(Sarif.Run("T", [Sarif.Result("R1", "fp-occ", "msg 1")]));
        using var upload1 = await api.UploadAsync("occ-5s-proj", bytes1);
        upload1.EnsureSuccessStatusCode();

        factory.Time.Advance(TimeSpan.FromSeconds(5));

        var bytes2 = Sarif.Log(Sarif.Run("T", [Sarif.Result("R1", "fp-occ", "msg 2")]));
        using var upload2 = await api.UploadAsync("occ-5s-proj", bytes2);
        upload2.EnsureSuccessStatusCode();

        var findingId = await GetFindingIdAsync(api, "occ-5s-proj");
        var client = await CreateLoggedInClientAsync(factory, key);
        var response = await client.GetAsync($"/findings/{findingId}", ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync(ct);
        Assert.DoesNotContain("Same run", html, StringComparison.Ordinal);

        var timeMatches = Regex.Matches(html, @"<time datetime=""[^""]+"">(\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2} UTC)</time>");
        var occTimes = timeMatches.Select(m => m.Groups[1].Value).Distinct(StringComparer.Ordinal).ToList();
        Assert.True(occTimes.Count >= 2, "Expected two different occurrence times.");

        var runIds = Regex.Matches(html, @"<code class=""muted"">([0-9a-f]{8})</code>")
            .Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(2, runIds.Count);
        Assert.NotEqual(runIds[0], runIds[1]);
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex AntiforgeryTokenRegex();
}
