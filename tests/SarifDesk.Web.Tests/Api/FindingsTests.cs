using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SarifDesk.Core.Keys;
using SarifDesk.Web.Tests.Infrastructure;
using Xunit;

namespace SarifDesk.Web.Tests.Api;

[Collection(PostgresGroup.Name)]
[Trait("Category", "Integration")]
public sealed class FindingsTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Slug = "demo-shop";

    private static readonly string[] AuthStatuses = ["401", "403", "429"];
    private static readonly string[] UploadStatuses = ["400", "404", "413", "415", "422"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly SarifDeskFactory _factory = new(postgres.ConnectionString);
    private HttpClient _client = null!;
    private HttpClient _uploader = null!;

    public async ValueTask InitializeAsync()
    {
        await postgres.ResetAsync();
        _client = await _factory.CreateClientAsync(KeyScope.Triage);
        _uploader = await _factory.CreateClientAsync(KeyScope.Ingest);
        using var created = await _client.PostAsJsonAsync("/api/v1/projects", new { slug = Slug, name = "Demo Shop" }, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
    }

    public async ValueTask DisposeAsync() => await _factory.DisposeAsync();

    [Fact]
    public async Task Findings_FilterByStatusAndLevel_ReturnsMatching()
    {
        await UploadDemoAsync(3);

        Assert.Equal(["demo.hardcoded-secret"], await RuleIdsAsync("?status=Regressed"));
        Assert.Equal(["demo.weak-hash"], await RuleIdsAsync("?status=Fixed&level=note"));
        Assert.Equal(
            ["demo.sqli", "demo.hardcoded-secret", "demo.missing-csrf"], await RuleIdsAsync("?status=Open&status=Regressed&level=error"));
        Assert.Empty(await RuleIdsAsync("?status=Fixed&level=error"));
        Assert.Equal(5, (await RuleIdsAsync("?tool=Semgrep%20OSS&triage=Untriaged")).Count);
        Assert.Empty(await RuleIdsAsync("?tool=Trivy"));
        Assert.Empty(await RuleIdsAsync("?triage=Confirmed"));
    }

    [Theory]
    [InlineData("status=bogus", "status")]
    [InlineData("status=1", "status")]
    [InlineData("triage=Open", "triage")]
    [InlineData("level=fatal", "level")]
    [InlineData("q=a%00", "q")]
    [InlineData("tool=a%00", "tool")]
    [InlineData("q=aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "q")]
    [InlineData("pageSize=201", "pageSize")]
    public async Task Findings_BadQuery_Returns400(string query, string field)
    {
        using var response = await _client.GetAsync($"/api/v1/projects/{Slug}/findings?{query}", Ct);

        var problem = await response.AssertProblemAsync(HttpStatusCode.BadRequest, "validation-failed");
        Assert.NotNull(problem["errors"]![field]);
    }

    [Fact]
    public async Task Findings_Q_WithPercent_IsLiteral()
    {
        await UploadAsync(Sarif.Log(Sarif.Run(
            "T",
            [Sarif.Result("plain", "1"), Sarif.Result("has%percent", "2"), Sarif.Result("has_under", "3"), Sarif.Result(@"back\slash", "4")])));

        Assert.Equal(["has%percent"], await RuleIdsAsync("?q=%25"));
        Assert.Equal(["has_under"], await RuleIdsAsync("?q=_"));
        Assert.Equal([@"back\slash"], await RuleIdsAsync("?q=%5C"));
        Assert.Equal(["plain"], await RuleIdsAsync("?q=PLAIN"));
        Assert.Empty(await RuleIdsAsync("?q=%27%20OR%201%3D1--"));
    }

    [Fact]
    public async Task Findings_Q_MatchesTitleAndLocation()
    {
        await UploadDemoAsync(1);

        Assert.Equal(["demo.weak-hash"], await RuleIdsAsync("?q=md5%20hash"));
        Assert.Equal(["demo.sqli"], await RuleIdsAsync("?q=SearchRepo"));
    }

    [Fact]
    public async Task Findings_Order_SeverityThenLastSeen()
    {
        object Rule(string id, string? severity) => severity is null
            ? new { id }
            : new { id, properties = new Dictionary<string, string> { ["security-severity"] = severity } };
        await UploadAsync(Sarif.Log(Sarif.Run(
            "T",
            [Sarif.Result("none", "1"), Sarif.Result("low", "2"), Sarif.Result("older", "3")],
            [Rule("low", "2.0"), Rule("older", "9.0")])));
        await UploadAsync(Sarif.Log(Sarif.Run("U", [Sarif.Result("newer", "4")], [Rule("newer", "9.0")])));

        Assert.Equal(["newer", "older", "low", "none"], await RuleIdsAsync(string.Empty));
        Assert.Equal(["low", "none"], await RuleIdsAsync("?page=2&pageSize=2"));
    }

    [Fact]
    public async Task FindingDetail_HasOccurrencesNewestFirst()
    {
        var runs = await UploadDemoAsync(3);
        var id = await FindingIdAsync("demo.sqli");

        var detail = await GetAsync($"/api/v1/findings/{id}");

        Assert.Equal("demo.sqli", (string?)detail["ruleId"]);
        Assert.Equal("error", (string?)detail["level"]);
        Assert.Equal("Open", (string?)detail["status"]);
        Assert.Equal(8.8m, (decimal)detail["securitySeverity"]!);
        Assert.StartsWith("v1:", (string?)detail["fingerprint"], StringComparison.Ordinal);
        Assert.Equal(["security", "sql-injection"], detail["tags"]!.AsArray().Select(t => (string)t!));
        Assert.Equal((string?)runs[0]["id"], (string?)detail["firstSeenRunId"]);
        Assert.Equal((string?)runs[2]["id"], (string?)detail["lastSeenRunId"]);
        Assert.Null(detail["fixedInRunId"]);
        Assert.Equal(
            runs.AsEnumerable().Reverse().Select(r => (string)r["id"]!),
            detail["occurrences"]!.AsArray().Select(o => (string)o!["runId"]!));
        Assert.EndsWith("Z", (string?)detail["occurrences"]![0]!["runCreatedAt"], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Triage_Update_PersistsStateNoteTimestampAndKey()
    {
        await UploadDemoAsync(1);
        var id = await FindingIdAsync("demo.sqli");
        _factory.Time.Advance(TimeSpan.FromHours(1));

        using var response = await PatchAsync(id, """{"state":"AcceptedRisk","note":"ok\u202e for now\nsee ticket"}""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.ReadNodeAsync();
        Assert.Equal("AcceptedRisk", (string?)body["triage"]);
        Assert.Equal("ok for now\nsee ticket", (string?)body["triageNote"]);
        Assert.Equal("New", (string?)body["status"]);
        await using var db = postgres.CreateContext();
        var finding = await db.Findings.SingleAsync(f => f.RuleId == "demo.sqli", Ct);
        Assert.Equal(_factory.Time.GetUtcNow(), finding.TriagedAt);
        var key = await db.ApiKeys.SingleAsync(k => k.Id == finding.TriagedByKeyId, Ct);
        Assert.Contains("triage", key.Scopes);

        using var cleared = await PatchAsync(id, """{"state":"Confirmed"}""");
        Assert.Null((await cleared.ReadNodeAsync())["triageNote"]);
    }

    [Fact]
    public async Task Triage_Note2001Chars_Returns400()
    {
        await UploadDemoAsync(1);
        var id = await FindingIdAsync("demo.sqli");

        using var tooLong = await PatchAsync(id, $$"""{"state":"Confirmed","note":"{{new string('a', 2001)}}"}""");
        var problem = await tooLong.AssertProblemAsync(HttpStatusCode.BadRequest, "validation-failed");
        Assert.NotNull(problem["errors"]!["note"]);

        using var atLimit = await PatchAsync(id, $$"""{"state":"Confirmed","note":"{{new string('a', 2000)}}"}""");
        Assert.Equal(HttpStatusCode.OK, atLimit.StatusCode);
    }

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{"state":"Nope"}""")]
    [InlineData("""{"state":"1"}""")]
    [InlineData("""{"state":1}""")]
    [InlineData("null")]
    public async Task Triage_BadBody_Returns400(string json)
    {
        using var response = await PatchAsync(Guid.CreateVersion7().ToString(), json);

        await response.AssertProblemAsync(HttpStatusCode.BadRequest, "validation-failed");
    }

    [Fact]
    public async Task Triage_UnknownFindingOrReadKey_ReturnsProblem()
    {
        using var missing = await PatchAsync(Guid.CreateVersion7().ToString(), """{"state":"Confirmed"}""");
        await missing.AssertProblemAsync(HttpStatusCode.NotFound, "not-found");

        using var reader = await _factory.CreateClientAsync(KeyScope.Read);
        using var forbidden = await reader.PatchAsJsonAsync(
            $"/api/v1/findings/{Guid.CreateVersion7()}/triage", new { state = "Confirmed" }, Ct);
        await forbidden.AssertProblemAsync(HttpStatusCode.Forbidden, "forbidden");
    }

    [Fact]
    public async Task Triage_SurvivesFixAndRegress()
    {
        await UploadAsync(Sarif.Fixture("demo/run1.sarif"));
        var id = await FindingIdAsync("demo.hardcoded-secret");
        using var patched = await PatchAsync(id, """{"state":"FalsePositive","note":"test value"}""");
        Assert.Equal(HttpStatusCode.OK, patched.StatusCode);

        await UploadAsync(Sarif.Fixture("demo/run2.sarif"));
        var fixedState = await GetAsync($"/api/v1/findings/{id}");
        Assert.Equal(("Fixed", "FalsePositive"), ((string?)fixedState["status"], (string?)fixedState["triage"]));

        await UploadAsync(Sarif.Fixture("demo/run3.sarif"));
        var regressed = await GetAsync($"/api/v1/findings/{id}");
        Assert.Equal(("Regressed", "FalsePositive"), ((string?)regressed["status"], (string?)regressed["triage"]));
        Assert.Equal("test value", (string?)regressed["triageNote"]);
    }

    [Fact]
    public async Task Diff_DemoRun1VsRun2_IntroducedAndFixedCorrect()
    {
        var runs = await UploadDemoAsync(2);

        var diff = await GetAsync($"/api/v1/runs/{runs[0]["id"]}/diff/{runs[1]["id"]}");

        Assert.Equal((string?)runs[0]["id"], (string?)diff["base"]!["id"]);
        Assert.Equal((string?)runs[1]["id"], (string?)diff["head"]!["id"]);
        Assert.Equal(["demo.missing-csrf"], Rules(diff["introduced"]!));
        Assert.Equal(["demo.hardcoded-secret", "demo.weak-hash"], Rules(diff["fixed"]!));
        Assert.Equal(2, (int)diff["unchangedCount"]!);

        var reversed = await GetAsync($"/api/v1/runs/{runs[1]["id"]}/diff/{runs[0]["id"]}?pageSize=1&page=2");
        Assert.Equal(["demo.weak-hash"], Rules(reversed["introduced"]!));
        Assert.Equal(2, (int)reversed["introduced"]!["total"]!);
    }

    [Fact]
    public async Task Diff_DifferentTools_Returns422()
    {
        using var upload = await _uploader.UploadAsync(Slug, Sarif.Fixture("multi-run.sarif"));
        var runs = (await upload.ReadNodeAsync())["runs"]!.AsArray();

        using var response = await _client.GetAsync($"/api/v1/runs/{runs[0]!["id"]}/diff/{runs[1]!["id"]}", Ct);
        await response.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "runs-not-comparable");

        using var other = await _client.PostAsJsonAsync("/api/v1/projects", new { slug = "other", name = "Other" }, Ct);
        using var otherUpload = await _uploader.UploadAsync("other", Sarif.Fixture("multi-run.sarif"));
        var otherRun = (await otherUpload.ReadNodeAsync())["runs"]![0]!;
        using var crossProject = await _client.GetAsync($"/api/v1/runs/{runs[0]!["id"]}/diff/{otherRun["id"]}", Ct);
        await crossProject.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "runs-not-comparable");
    }

    [Fact]
    public async Task Runs_ListAndGet_NewestFirstWithToolFilter()
    {
        var runs = await UploadDemoAsync(3);
        await UploadAsync(Sarif.Log(Sarif.Run("Other", [])));

        var page = await GetAsync($"/api/v1/projects/{Slug}/runs?tool=Semgrep%20OSS&pageSize=2");
        var one = await GetAsync($"/api/v1/runs/{runs[0]["id"]}");

        Assert.Equal(3, (int)page["total"]!);
        Assert.Equal(
            [(string)runs[2]["id"]!, (string)runs[1]["id"]!], page["items"]!.AsArray().Select(r => (string)r!["id"]!));
        Assert.Equal(Slug, (string?)one["projectSlug"]);
        Assert.Equal(4, (int)one["counts"]!["new"]!);
        var summary = await GetAsync($"/api/v1/projects/{Slug}");
        Assert.Equal(["Other", "Semgrep OSS"], summary["tools"]!.AsArray().Select(t => (string)t!));
        Assert.Equal(1, (int)summary["fixedCount"]!);
        Assert.Equal(1, (int)summary["regressedCount"]!);
        Assert.Equal(3, (int)summary["openCount"]!);
    }

    [Fact]
    public async Task Trend_Returns30OldestFirst()
    {
        var ids = new List<string>();
        for (var i = 0; i < 31; i++)
        {
            ids.Add((string)(await UploadAsync(Sarif.Log(Sarif.Run("T", [Sarif.Result("r", "f" + i)]))))["id"]!);
        }

        var trend = (await GetAsync($"/api/v1/projects/{Slug}/trend")).AsArray();

        Assert.Equal(ids.Skip(1), trend.Select(p => (string)p!["runId"]!));
        Assert.Equal((1, 1, 1, 0), (
            (int)trend[0]!["total"]!, (int)trend[0]!["new"]!, (int)trend[0]!["fixed"]!, (int)trend[0]!["regressed"]!));
        Assert.Equal(2, (await GetAsync($"/api/v1/projects/{Slug}/trend?limit=2")).AsArray().Count);
        Assert.Empty((await GetAsync($"/api/v1/projects/{Slug}/trend?tool=none")).AsArray());

        using var bad = await _client.GetAsync($"/api/v1/projects/{Slug}/trend?limit=101", Ct);
        await bad.AssertProblemAsync(HttpStatusCode.BadRequest, "validation-failed");
    }

    [Theory]
    [InlineData("/api/v1/projects/nope/findings")]
    [InlineData("/api/v1/projects/nope/runs")]
    [InlineData("/api/v1/projects/nope/trend")]
    [InlineData("/api/v1/projects/Not_A_Slug")]
    [InlineData("/api/v1/projects/Not_A_Slug/findings")]
    [InlineData("/api/v1/projects/Not_A_Slug/runs")]
    [InlineData("/api/v1/findings/0190a000-0000-7000-8000-000000000000")]
    [InlineData("/api/v1/findings/not-a-guid")]
    [InlineData("/api/v1/runs/0190a000-0000-7000-8000-000000000000")]
    [InlineData("/api/v1/runs/0190a000-0000-7000-8000-000000000000/diff/0190a000-0000-7000-8000-000000000001")]
    public async Task Get_Unknown_Returns404(string path)
    {
        using var response = await _client.GetAsync(path, Ct);

        await response.AssertProblemAsync(HttpStatusCode.NotFound, "not-found");
    }

    [Fact]
    public async Task ApiRoutes_EveryOneRequiresAScopeAndRejectsAnonymous()
    {
        using var anonymous = _factory.CreateClient();
        var endpoints = _factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText!.StartsWith("/api/", StringComparison.Ordinal))
            .ToList();

        Assert.Equal(11, endpoints.Count);
        foreach (var endpoint in endpoints)
        {
            Assert.Contains(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(), a => a.Policy is "Ingest" or "Read" or "Triage");
            var method = endpoint.Metadata.GetRequiredMetadata<HttpMethodMetadata>().HttpMethods.Single();
            var path = string.Join('/', endpoint.RoutePattern.RawText!.Split('/').Select(s =>
                s.EndsWith(":guid}", StringComparison.Ordinal) ? Guid.Empty.ToString() : s == "{slug}" ? Slug : s));
            using var request = new HttpRequestMessage(new HttpMethod(method), path);
            using var response = await anonymous.SendAsync(request, Ct);
            await response.AssertProblemAsync(HttpStatusCode.Unauthorized, "unauthenticated");
        }
    }

    [Fact]
    public async Task OpenApi_Document_ListsAllV1Routes()
    {
        using var anonymous = _factory.CreateClient();

        using var response = await anonymous.GetAsync("/openapi/v1.json", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var document = await response.ReadNodeAsync();
        Assert.StartsWith("3.1", (string?)document["openapi"], StringComparison.Ordinal);
        var operations = document["paths"]!.AsObject()
            .SelectMany(path => path.Value!.AsObject().Select(op => $"{op.Key.ToUpperInvariant()} {path.Key}"));
        string[] expected =
        [
            "GET /api/v1/findings/{findingId}",
            "GET /api/v1/projects",
            "GET /api/v1/projects/{slug}",
            "GET /api/v1/projects/{slug}/findings",
            "GET /api/v1/projects/{slug}/runs",
            "GET /api/v1/projects/{slug}/trend",
            "GET /api/v1/runs/{baseRunId}/diff/{headRunId}",
            "GET /api/v1/runs/{runId}",
            "PATCH /api/v1/findings/{findingId}/triage",
            "POST /api/v1/projects",
            "POST /api/v1/projects/{slug}/runs",
        ];
        Assert.Equal(expected, operations.Where(o => o.Contains("/api/", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
        var upload = document["paths"]!["/api/v1/projects/{slug}/runs"]!["post"]!;
        Assert.NotNull(upload["requestBody"]!["content"]!["application/sarif+json"]);
    }

    [Fact]
    public async Task OpenApi_Document_HasSecuritySchemeErrorsAndOptionalNote()
    {
        using var anonymous = _factory.CreateClient();
        using var response = await anonymous.GetAsync("/openapi/v1.json", Ct);
        var document = await response.ReadNodeAsync();

        var scheme = document["components"]!["securitySchemes"]!["ApiKey"]!;
        Assert.Equal(("http", "bearer"), ((string?)scheme["type"], (string?)scheme["scheme"]));
        Assert.NotNull(document["security"]![0]!["ApiKey"]);
        foreach (var path in document["paths"]!.AsObject().Where(p => p.Key.StartsWith("/api/", StringComparison.Ordinal)))
        {
            foreach (var operation in path.Value!.AsObject())
            {
                var responses = operation.Value!["responses"]!.AsObject();
                Assert.All(AuthStatuses, status => Assert.True(responses.ContainsKey(status), path.Key + status));
            }
        }

        var upload = document["paths"]!["/api/v1/projects/{slug}/runs"]!["post"]!["responses"]!.AsObject();
        Assert.All(UploadStatuses, status => Assert.True(upload.ContainsKey(status), status));

        var update = document["components"]!["schemas"]!["TriageUpdate"]!;
        Assert.Equal(["state"], update["required"]!.AsArray().Select(r => (string)r!));
        Assert.Equal(
            ["Untriaged", "Confirmed", "AcceptedRisk", "FalsePositive"],
            update["properties"]!["state"]!["enum"]!.AsArray().Select(v => (string)v!));
    }

    [Fact]
    public async Task Triage_StateIsCaseInsensitive()
    {
        await UploadDemoAsync(1);

        using var response = await PatchAsync(await FindingIdAsync("demo.sqli"), """{"state":"falsepositive"}""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("FalsePositive", (string?)(await response.ReadNodeAsync())["triage"]);
    }

    [Theory]
    [InlineData("""{"state":""")]
    [InlineData("""{"state":"Confirmed","note":"\ud800"}""")]
    [InlineData("""{"state":1}""")]
    public async Task Triage_UnreadableBody_HasErrorsMap(string json)
    {
        using var response = await PatchAsync(Guid.CreateVersion7().ToString(), json);

        var problem = await response.AssertProblemAsync(HttpStatusCode.BadRequest, "validation-failed");
        Assert.NotNull(problem["errors"]!["body"]);
    }

    [Theory]
    [InlineData("PATCH", false)]
    [InlineData("PATCH", true)]
    [InlineData("POST", false)]
    [InlineData("POST", true)]
    public async Task JsonBody_Over64KiB_Returns413(string method, bool chunked)
    {
        var path = method == "POST" ? "/api/v1/projects" : $"/api/v1/findings/{Guid.CreateVersion7()}/triage";
        var bytes = Encoding.UTF8.GetBytes($$"""{"state":"Confirmed","note":"{{new string('a', 1_000_000)}}"}""");
        using var content = chunked ? new StreamContent(new ForwardOnlyStream(bytes)) : (HttpContent)new ByteArrayContent(bytes);
        content.Headers.ContentType = new("application/json");
        using var request = new HttpRequestMessage(new HttpMethod(method), path) { Content = content };

        using var response = await _client.SendAsync(request, Ct);

        await response.AssertProblemAsync(HttpStatusCode.RequestEntityTooLarge, "payload-too-large");
    }

    private sealed class ForwardOnlyStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }

    private static List<string> Rules(JsonNode page) =>
        page["items"]!.AsArray().Select(i => (string)i!["ruleId"]!).ToList();

    private async Task<JsonNode> GetAsync(string path)
    {
        using var response = await _client.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.ReadNodeAsync();
    }

    private async Task<List<string>> RuleIdsAsync(string query) =>
        Rules(await GetAsync($"/api/v1/projects/{Slug}/findings{query}"));

    private async Task<string> FindingIdAsync(string ruleId)
    {
        var page = await GetAsync($"/api/v1/projects/{Slug}/findings");
        return (string)page["items"]!.AsArray().Single(i => (string)i!["ruleId"]! == ruleId)!["id"]!;
    }

    private async Task<JsonNode> UploadAsync(byte[] bytes)
    {
        _factory.Time.Advance(TimeSpan.FromMinutes(1));
        using var response = await _uploader.UploadAsync(Slug, bytes);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.ReadNodeAsync())["runs"]![0]!;
    }

    private async Task<List<JsonNode>> UploadDemoAsync(int count)
    {
        var runs = new List<JsonNode>();
        for (var i = 1; i <= count; i++)
        {
            runs.Add(await UploadAsync(Sarif.Fixture($"demo/run{i}.sarif")));
        }

        return runs;
    }

    private async Task<HttpResponseMessage> PatchAsync(string findingId, string json)
    {
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        return await _client.PatchAsync($"/api/v1/findings/{findingId}/triage", content, Ct);
    }
}
