using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using SarifDesk.Core.Findings;
using SarifDesk.Core.Keys;
using SarifDesk.Data.Entities;
using SarifDesk.Web.Tests.Infrastructure;
using Xunit;

namespace SarifDesk.Web.Tests.Api;

[Collection(PostgresGroup.Name)]
[Trait("Category", "Integration")]
public sealed class IngestTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Slug = "demo-shop";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly SarifDeskFactory _factory = new(postgres.ConnectionString);
    private HttpClient _client = null!;

    public async ValueTask InitializeAsync()
    {
        await postgres.ResetAsync();
        await using (var db = postgres.CreateContext())
        {
            db.Projects.Add(new Project { Id = Guid.CreateVersion7(), Slug = Slug, Name = "Demo Shop" });
            await db.SaveChangesAsync(Ct);
        }

        _client = await _factory.CreateClientAsync(KeyScope.Ingest);
    }

    public async ValueTask DisposeAsync() => await _factory.DisposeAsync();

    [Fact]
    public async Task Upload_SemgrepFixture_Returns201AndCounts()
    {
        using var response = await _client.UploadAsync(
            Slug, Sarif.Fixture("semgrep-basic.sarif"), "?commit=0123abc&branch=feature/x", "application/json");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.ReadNodeAsync();
        Assert.False((bool)body["duplicate"]!);
        var run = Assert.Single(body["runs"]!.AsArray())!;
        Assert.Equal(Slug, (string?)run["projectSlug"]);
        Assert.Equal("Semgrep OSS", (string?)run["toolName"]);
        Assert.Equal("1.95.0", (string?)run["toolVersion"]);
        Assert.Equal("0123abc", (string?)run["commit"]);
        Assert.Equal("feature/x", (string?)run["branch"]);
        Assert.True((bool)run["executionSuccessful"]!);
        Assert.Equal("2026-01-05T09:00:00Z", (string?)run["createdAt"]);
        AssertCounts(run, total: 2, added: 2, @fixed: 0, regressed: 0);

        await using var db = postgres.CreateContext();
        var finding = await db.Findings.SingleAsync(f => f.RuleId == "csharp.lang.security.sqli-string-format", Ct);
        Assert.Equal("SQL query constructed with string interpolation", finding.Title);
        Assert.Equal(8.8m, finding.SecuritySeverity);
        Assert.Equal(Level.Error, finding.Level);
        Assert.Equal(FindingStatus.New, finding.Status);
        Assert.Equal(TriageState.Untriaged, finding.Triage);
        Assert.Equal(42, finding.StartLine);
        Assert.Equal(["security", "sql-injection", "cwe-89"], finding.Tags);
        Assert.Equal(2, await db.Occurrences.CountAsync(Ct));
    }

    [Fact]
    public async Task Upload_SameBytesTwice_SecondIs200Duplicate_NoNewRows()
    {
        var bytes = Sarif.Fixture("semgrep-basic.sarif");
        var first = await (await _client.UploadAsync(Slug, bytes)).ReadNodeAsync();

        using var response = await _client.UploadAsync(Slug, bytes);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var second = await response.ReadNodeAsync();
        Assert.True((bool)second["duplicate"]!);
        Assert.Equal(first["runs"]!.ToJsonString(), second["runs"]!.ToJsonString());
        await using var db = postgres.CreateContext();
        Assert.Equal(1, await db.Runs.CountAsync(Ct));
        Assert.Equal(2, await db.Findings.CountAsync(Ct));
        Assert.Equal(2, await db.Occurrences.CountAsync(Ct));
    }

    [Fact]
    public async Task Upload_DemoSequence_ProducesNewFixedRegressed()
    {
        AssertCounts(await UploadRunAsync(Sarif.Fixture("demo/run1.sarif")), total: 4, added: 4, @fixed: 0, regressed: 0);
        AssertCounts(await UploadRunAsync(Sarif.Fixture("demo/run2.sarif")), total: 3, added: 1, @fixed: 2, regressed: 0);
        var third = await UploadRunAsync(Sarif.Fixture("demo/run3.sarif"));
        AssertCounts(third, total: 4, added: 0, @fixed: 0, regressed: 1);

        await using var db = postgres.CreateContext();
        var findings = await db.Findings.ToDictionaryAsync(f => f.RuleId, Ct);
        Assert.Equal(5, findings.Count);
        Assert.Equal(FindingStatus.Regressed, findings["demo.hardcoded-secret"].Status);
        Assert.Null(findings["demo.hardcoded-secret"].FixedInRunId);
        Assert.Equal(FindingStatus.Fixed, findings["demo.weak-hash"].Status);
        Assert.NotNull(findings["demo.weak-hash"].FixedInRunId);
        Assert.Equal(FindingStatus.Open, findings["demo.sqli"].Status);
        Assert.Equal(Guid.Parse((string)third["id"]!), findings["demo.sqli"].LastSeenRunId);
        Assert.NotEqual(findings["demo.sqli"].FirstSeenRunId, findings["demo.sqli"].LastSeenRunId);
    }

    [Fact]
    public async Task Upload_MultiRun_CreatesTwoRuns()
    {
        using var response = await _client.UploadAsync(Slug, Sarif.Fixture("multi-run.sarif"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var runs = (await response.ReadNodeAsync())["runs"]!.AsArray();
        Assert.Equal(["Semgrep OSS", "Trivy"], runs.Select(r => (string)r!["toolName"]!));
        Assert.Equal([0, 1], runs.Select(r => (int)r!["runIndex"]!));
    }

    [Fact]
    public async Task Upload_DuplicateAndSkippedResults_AreCounted()
    {
        var bytes = Sarif.Log(Sarif.Run("T",
        [
            Sarif.Result("r", "same", "first"),
            Sarif.Result("r", "same", "second"),
            new { ruleId = "r", kind = "pass", message = new { text = "ok" } },
        ]));

        var run = await UploadRunAsync(bytes);

        Assert.Equal(1, (int)run["counts"]!["total"]!);
        Assert.Equal(1, (int)run["counts"]!["duplicates"]!);
        Assert.Equal(1, (int)run["counts"]!["skipped"]!);
        await using var db = postgres.CreateContext();
        Assert.Equal("first", (await db.Findings.SingleAsync(Ct)).LatestMessage);
    }

    [Fact]
    public async Task Upload_11MiB_Returns413()
    {
        using var response = await _client.UploadAsync(Slug, new byte[11 * 1024 * 1024]);

        await response.AssertProblemAsync(HttpStatusCode.RequestEntityTooLarge, "payload-too-large");
    }

    [Fact]
    public async Task Upload_ChunkedOverLimit_Returns413()
    {
        await using var factory = new SarifDeskFactory(
            postgres.ConnectionString, new Dictionary<string, string> { ["SarifDesk:MaxUploadBytes"] = "100000" });
        using var client = await factory.CreateClientAsync(KeyScope.Ingest);
        using var content = new StreamContent(new ForwardOnlyStream(new byte[200_000]));
        content.Headers.ContentType = new("application/json");
        Assert.Null(content.Headers.ContentLength);

        using var response = await client.PostAsync($"/api/v1/projects/{Slug}/runs", content, Ct);

        await response.AssertProblemAsync(HttpStatusCode.RequestEntityTooLarge, "payload-too-large");
    }

    [Fact]
    public async Task Upload_ChunkedLargeWithinLimit_Returns201()
    {
        var bytes = Sarif.Log(Sarif.Run("T", [Sarif.Result("r", "f", new string('a', 300_000))]));
        using var content = new StreamContent(new ForwardOnlyStream(bytes));
        content.Headers.ContentType = new("application/json");

        using var response = await _client.PostAsync($"/api/v1/projects/{Slug}/runs", content, Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Theory]
    [InlineData("text/plain")]
    [InlineData("application/xml")]
    public async Task Upload_TextPlain_Returns415(string contentType)
    {
        using var response = await _client.UploadAsync(Slug, Sarif.Fixture("semgrep-basic.sarif"), contentType: contentType);

        await response.AssertProblemAsync(HttpStatusCode.UnsupportedMediaType, "unsupported-media-type");
    }

    [Theory]
    [InlineData("hostile/wrong-version.sarif", HttpStatusCode.UnprocessableEntity, "unsupported-sarif-version")]
    [InlineData("hostile/too-many-runs.sarif", HttpStatusCode.UnprocessableEntity, "too-many-runs")]
    [InlineData("hostile/result-without-rule.sarif", HttpStatusCode.UnprocessableEntity, "result-without-rule")]
    [InlineData("hostile/not-json.sarif", HttpStatusCode.BadRequest, "malformed-sarif")]
    public async Task Upload_WrongVersion_Returns422(string fixture, HttpStatusCode status, string code)
    {
        using var response = await _client.UploadAsync(Slug, Sarif.Fixture(fixture));

        await response.AssertProblemAsync(status, code);
    }

    [Fact]
    public async Task Upload_DeepNesting_Returns400()
    {
        using var response = await _client.UploadAsync(Slug, Sarif.Fixture("hostile/deep-nesting.sarif"));

        await response.AssertProblemAsync(HttpStatusCode.BadRequest, "malformed-sarif");
    }

    [Theory]
    [InlineData("""{"version":"2.1.0","runs":[]}""", HttpStatusCode.BadRequest, "malformed-sarif")]
    [InlineData("""{"version":"2.1.0","runs":[{"tool":{"driver":{}}}]}""", HttpStatusCode.UnprocessableEntity, "missing-tool-name")]
    [InlineData("", HttpStatusCode.BadRequest, "malformed-sarif")]
    public async Task Upload_InvalidShape_ReturnsProblem(string json, HttpStatusCode status, string code)
    {
        using var response = await _client.UploadAsync(Slug, Sarif.Text(json));

        await response.AssertProblemAsync(status, code);
    }

    [Fact]
    public async Task Upload_TooManyResultsOrRules_Returns422()
    {
        var results = Sarif.Log(Sarif.Run("T", Enumerable.Range(0, 20_001).Select(_ => (object)new { ruleId = "r" })));
        using var tooManyResults = await _client.UploadAsync(Slug, results);
        await tooManyResults.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "too-many-results");

        var rules = Sarif.Log(Sarif.Run("T", [], Enumerable.Range(0, 5_001).Select(i => (object)new { id = "r" + i })));
        using var tooManyRules = await _client.UploadAsync(Slug, rules);
        await tooManyRules.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "too-many-rules");
    }

    [Fact]
    public async Task Upload_SecondRunInvalid_StoresNothing()
    {
        var bytes = Sarif.Log(Sarif.Run("T", [Sarif.Result("r", "f")]), Sarif.Run("U", [new { message = new { text = "x" } }]));

        using var response = await _client.UploadAsync(Slug, bytes);

        await response.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "result-without-rule");
        await using var db = postgres.CreateContext();
        Assert.Equal(0, await db.Runs.CountAsync(Ct));
        Assert.Equal(0, await db.Findings.CountAsync(Ct));
    }

    [Fact]
    public async Task Upload_BidiFixture_StoredWithoutControlChars()
    {
        using var response = await _client.UploadAsync(Slug, Sarif.Fixture("hostile/bidi-and-control.sarif"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        await using var db = postgres.CreateContext();
        var finding = await db.Findings.SingleAsync(Ct);
        var occurrence = await db.Occurrences.SingleAsync(Ct);
        foreach (var text in new[] { finding.Title, finding.LatestMessage, occurrence.Message })
        {
            Assert.DoesNotContain(text, c => char.IsControl(c) || c is >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069');
        }

        Assert.Equal("TrojanSource check", finding.Title);
    }

    [Fact]
    public async Task Upload_ControlCharsInEveryStoredString_AreStripped()
    {
        const string Dirty = "a\u0000\u202e";
        var bytes = Sarif.Log(new
        {
            tool = new
            {
                driver = new
                {
                    name = Dirty,
                    version = Dirty,
                    informationUri = Dirty,
                    rules = new[]
                    {
                        new { id = Dirty, shortDescription = new { text = Dirty }, helpUri = Dirty, properties = new { tags = new[] { Dirty } } },
                    },
                },
            },
            results = new[]
            {
                new
                {
                    ruleId = Dirty,
                    message = new { text = Dirty },
                    locations = new[]
                    {
                        new { physicalLocation = new { artifactLocation = new { uri = Dirty }, region = new { startLine = 0, startColumn = -1 } } },
                    },
                },
            },
        });

        using var response = await _client.UploadAsync(Slug, bytes);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        await using var db = postgres.CreateContext();
        var run = await db.Runs.SingleAsync(Ct);
        var finding = await db.Findings.SingleAsync(Ct);
        var occurrence = await db.Occurrences.SingleAsync(Ct);
        Assert.All(
            new[]
            {
                run.ToolName, run.ToolVersion, run.ToolUri, finding.ToolName, finding.RuleId, finding.Title, finding.HelpUri,
                Assert.Single(finding.Tags), finding.LatestMessage, finding.LocationUri, occurrence.Message, occurrence.LocationUri,
            },
            value => Assert.Equal("a", value));
        Assert.Null(finding.StartLine);
        Assert.Null(occurrence.StartColumn);
    }

    [Fact]
    public async Task Upload_MarkdownFixture_NoMarkdownStored()
    {
        using var response = await _client.UploadAsync(Slug, Sarif.Fixture("hostile/markdown-xss.sarif"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        await using var db = postgres.CreateContext();
        var finding = await db.Findings.SingleAsync(Ct);
        var stored = string.Join('|', finding.Title, finding.LatestMessage, (await db.Occurrences.SingleAsync(Ct)).Message);
        Assert.DoesNotContain("<script", stored, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("**", stored, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Upload_TwoConcurrentSameTool_NoDuplicateFindings()
    {
        byte[] Body(string marker) => Sarif.Log(Sarif.Run(
            "T", Enumerable.Range(0, 300).Select(i => Sarif.Result("r", "shared-" + i, marker))));

        var responses = await Task.WhenAll(_client.UploadAsync(Slug, Body("one")), _client.UploadAsync(Slug, Body("two")));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        await using var db = postgres.CreateContext();
        Assert.Equal(300, await db.Findings.CountAsync(Ct));
        Assert.Equal(600, await db.Occurrences.CountAsync(Ct));
        Assert.Equal([0, 300], (await db.Runs.Select(r => r.NewCount).ToListAsync(Ct)).Order());
    }

    [Fact]
    public async Task Upload_ConcurrentIdenticalBytes_StoresOnce()
    {
        var bytes = Sarif.Log(Sarif.Run("T", Enumerable.Range(0, 300).Select(i => Sarif.Result("r", "f" + i))));

        var responses = await Task.WhenAll(_client.UploadAsync(Slug, bytes), _client.UploadAsync(Slug, bytes));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Created], responses.Select(r => r.StatusCode).Order());
        await using var db = postgres.CreateContext();
        Assert.Equal(1, await db.Runs.CountAsync(Ct));
    }

    [Fact]
    public async Task Upload_UnknownProject_Returns404()
    {
        using var response = await _client.UploadAsync("nope", Sarif.Fixture("semgrep-basic.sarif"));

        await response.AssertProblemAsync(HttpStatusCode.NotFound, "not-found");
    }

    [Theory]
    [InlineData("?commit=abc", "commit")]
    [InlineData("?commit=zzzzzzz", "commit")]
    [InlineData("?commit=0123abc%0A", "commit")]
    [InlineData("?branch=a%00b", "branch")]
    [InlineData("?branch=a%E2%80%AEb", "branch")]
    public async Task Upload_BadCommitQuery_Returns400(string query, string field)
    {
        using var response = await _client.UploadAsync(Slug, Sarif.Fixture("semgrep-basic.sarif"), query);

        var problem = await response.AssertProblemAsync(HttpStatusCode.BadRequest, "validation-failed");
        Assert.NotNull(problem["errors"]![field]);
    }

    [Fact]
    public async Task Upload_ReadKey_Returns403()
    {
        using var client = await _factory.CreateClientAsync(KeyScope.Read | KeyScope.Triage);

        using var response = await client.UploadAsync(Slug, Sarif.Fixture("semgrep-basic.sarif"));

        await response.AssertProblemAsync(HttpStatusCode.Forbidden, "forbidden");
    }

    [Fact]
    public async Task Upload_EleventhInWindow_Returns429()
    {
        await using var factory = new SarifDeskFactory(
            postgres.ConnectionString, new Dictionary<string, string> { ["SarifDesk:RateLimits:IngestPerMinute"] = "10" });
        using var client = await factory.CreateClientAsync(KeyScope.Ingest);
        var bytes = Sarif.Fixture("semgrep-basic.sarif");
        for (var i = 0; i < 10; i++)
        {
            using var allowed = await client.UploadAsync(Slug, bytes);
            Assert.True(allowed.IsSuccessStatusCode);
        }

        using var response = await client.UploadAsync(Slug, bytes);

        await response.AssertProblemAsync(HttpStatusCode.TooManyRequests, "rate-limited");
        Assert.NotNull(response.Headers.RetryAfter);
    }

    [Fact]
    [Trait("Category", "Perf")]
    public async Task Upload_5000Results_CompletesUnder5s()
    {
        var message = new string('m', 900);
        var bytes = Sarif.Log(Sarif.Run("T", Enumerable.Range(0, 5_000).Select(i => Sarif.Result("r", "f" + i, message))));

        var started = Stopwatch.GetTimestamp();
        using var response = await _client.UploadAsync(Slug, bytes);
        var elapsed = Stopwatch.GetElapsedTime(started);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        TestContext.Current.TestOutputHelper?.WriteLine($"5000 results, {bytes.Length} bytes: {elapsed.TotalSeconds:F2} s");
        Console.WriteLine($"PERF 5000 results, {bytes.Length} bytes: {elapsed.TotalSeconds:F2} s");
        Assert.True(elapsed < TimeSpan.FromSeconds(15), $"Ingest took {elapsed}.");
    }

    /// <summary>
    /// Cleaning a shared string once per result made this take minutes (quadratic); it now takes a second or two.
    /// The bound is generous so a slow CI runner passes while any one field going quadratic again does not.
    /// </summary>
    [Fact]
    public async Task Upload_LongSharedStrings_IsLinear()
    {
        var huge = new string('a', 1_000_000);
        var rule = new
        {
            id = huge,
            shortDescription = new { text = huge },
            helpUri = huge,
            properties = new { tags = new[] { huge } },
        };
        var results = Enumerable.Range(0, 2000).Select(i => (object)new { ruleIndex = 0, message = new { text = "m" + i } });
        var bytes = Sarif.Log(Sarif.Run(huge, results, [rule]));

        var started = Stopwatch.GetTimestamp();
        using var response = await _client.UploadAsync(Slug, bytes);
        var elapsed = Stopwatch.GetElapsedTime(started);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.True(elapsed < TimeSpan.FromSeconds(30), $"Ingest took {elapsed}.");
    }

    [Fact]
    public async Task Upload_OverLongNames_KeepTheSameFingerprint()
    {
        var bytes = Sarif.Log(Sarif.Run(new string('T', 300), [Sarif.Result(new string('R', 300), "pin")]));

        await UploadRunAsync(bytes);

        // SHA-256 of "<254 x T>…\n<254 x R>…\nfp\nid=pin", computed outside this code base.
        await using var db = postgres.CreateContext();
        Assert.Equal(
            "v1:8dd24e3b2a4a80d16a02483256601ea7c348c7f0e9dcc9ee8f0b50555fd4a64b",
            (await db.Findings.SingleAsync(Ct)).Fingerprint);
    }

    [Fact]
    public async Task Upload_OlderBytesAfterNewerUpload_IsIngestedAndRegresses()
    {
        var withFinding = Sarif.Log(Sarif.Run("T", [Sarif.Result("r", "f")]));
        await UploadRunAsync(withFinding);
        await UploadRunAsync(Sarif.Log(Sarif.Run("T", [])));

        // No clock advance: run order must not depend on it.
        using var response = await _client.UploadAsync(Slug, withFinding, "?commit=abcdef0");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var run = (await response.ReadNodeAsync())["runs"]![0]!;
        AssertCounts(run, total: 1, added: 0, @fixed: 0, regressed: 1);
        await using var db = postgres.CreateContext();
        Assert.Equal(FindingStatus.Regressed, (await db.Findings.SingleAsync(Ct)).Status);
        Assert.Equal(3, await db.Runs.CountAsync(Ct));

        using var again = await _client.UploadAsync(Slug, withFinding);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal((string?)run["id"], (string?)(await again.ReadNodeAsync())["runs"]![0]!["id"]);
    }

    [Fact]
    public async Task Upload_SameBytesWithoutClockAdvance_OrderStillHolds()
    {
        var a = Sarif.Log(Sarif.Run("T", [Sarif.Result("r", "a")]));
        var b = Sarif.Log(Sarif.Run("T", [Sarif.Result("r", "b")]));
        foreach (var body in new[] { a, b, a, b })
        {
            using var response = await _client.UploadAsync(Slug, body);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }
    }

    [Fact]
    public async Task Upload_FailedScan_MarksNothingFixed()
    {
        await UploadRunAsync(Sarif.Log(Sarif.Run("T", [Sarif.Result("r", "kept"), Sarif.Result("r", "absent")])));
        var failed = Sarif.Log(new
        {
            tool = new { driver = new { name = "T" } },
            invocations = new[] { new { executionSuccessful = false } },
            results = new[] { Sarif.Result("r", "kept", "seen"), Sarif.Result("r", "extra") },
        });

        var run = await UploadRunAsync(failed);

        Assert.False((bool)run["executionSuccessful"]!);
        AssertCounts(run, total: 2, added: 1, @fixed: 0, regressed: 0);
        await using var db = postgres.CreateContext();
        var findings = await db.Findings.OrderBy(f => f.FirstSeenAt).ToListAsync(Ct);
        Assert.Equal(3, findings.Count);
        Assert.DoesNotContain(findings, f => f.Status == FindingStatus.Fixed || f.FixedInRunId is not null);
        Assert.Equal("seen", findings.Single(f => f.Status == FindingStatus.Open).LatestMessage);
    }

    [Fact]
    public async Task Upload_SameToolTwiceInOneLog_MergesIntoOneRun()
    {
        var bytes = Sarif.Log(
            Sarif.Run("CodeQL", [Sarif.Result("r", "csharp"), Sarif.Result("r", "shared")]),
            Sarif.Run("Other", [Sarif.Result("r", "x")]),
            Sarif.Run("CodeQL", [Sarif.Result("r", "python"), Sarif.Result("r", "shared")]));

        using var response = await _client.UploadAsync(Slug, bytes);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var runs = (await response.ReadNodeAsync())["runs"]!.AsArray();
        Assert.Equal(["CodeQL", "Other"], runs.Select(r => (string)r!["toolName"]!));
        Assert.Equal([0, 1], runs.Select(r => (int)r!["runIndex"]!));
        AssertCounts(runs[0]!, total: 3, added: 3, @fixed: 0, regressed: 0);
        Assert.Equal(1, (int)runs[0]!["counts"]!["duplicates"]!);
        await using var db = postgres.CreateContext();
        Assert.Equal(4, await db.Findings.CountAsync(f => f.Status == FindingStatus.New, Ct));

        using var repeat = await _client.UploadAsync(Slug, bytes);
        Assert.Equal(HttpStatusCode.OK, repeat.StatusCode);
    }

    [Fact]
    public async Task Upload_SameBytesAfterOneToolMovedOn_IsIngestedAgain()
    {
        var both = Sarif.Log(Sarif.Run("A", [Sarif.Result("r", "a1")]), Sarif.Run("B", [Sarif.Result("r", "b1")]));
        await UploadRunAsync(both);
        await UploadRunAsync(Sarif.Log(Sarif.Run("B", [Sarif.Result("r", "b2")])));

        // A's latest run still has these bytes; B's does not, so this is not a duplicate.
        using var response = await _client.UploadAsync(Slug, both);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.False((bool)(await response.ReadNodeAsync())["duplicate"]!);
        await using var db = postgres.CreateContext();
        Assert.Equal(FindingStatus.Regressed, (await db.Findings.SingleAsync(f => f.ToolName == "B" && f.LatestMessage == "m" && f.FixedInRunId == null, Ct)).Status);
    }

    private static void AssertCounts(JsonNode run, int total, int added, int @fixed, int regressed)
    {
        var counts = run["counts"]!;
        Assert.Equal(
            (total, added, @fixed, regressed),
            ((int)counts["total"]!, (int)counts["new"]!, (int)counts["fixed"]!, (int)counts["regressed"]!));
    }

    private async Task<JsonNode> UploadRunAsync(byte[] bytes)
    {
        _factory.Time.Advance(TimeSpan.FromMinutes(1));
        using var response = await _client.UploadAsync(Slug, bytes);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.ReadNodeAsync())["runs"]![0]!;
    }

    private sealed class ForwardOnlyStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }
}
