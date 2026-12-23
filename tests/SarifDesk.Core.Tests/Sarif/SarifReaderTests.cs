using System.Text;
using SarifDesk.Core.Sarif;
using Xunit;

namespace SarifDesk.Core.Tests.Sarif;

public sealed class SarifReaderTests
{
    private static readonly SarifLimits DefaultLimits = new();

    private static ReadOnlyMemory<byte> LoadFixture(string relativePath)
    {
        var fullPath = Path.Combine(AppContext.BaseDirectory, "fixtures", "sarif", relativePath);
        return File.ReadAllBytes(fullPath);
    }

    private static ReadOnlyMemory<byte> Utf8(string json) => Encoding.UTF8.GetBytes(json);

    [Fact]
    public void Read_RuleIdMissing_UsesRuleIndex()
    {
        var log = SarifReader.Read(LoadFixture("codeql-basic.sarif"), DefaultLimits);

        var run = Assert.Single(log.Runs);
        Assert.Equal(2, run.Results.Count);
        Assert.Equal("cs/path-injection", run.Results[0].RuleId);
        Assert.Equal("cs/weak-crypto", run.Results[1].RuleId);
    }

    [Fact]
    public void Read_LevelMissing_UsesRuleDefaultThenWarning()
    {
        const string json = """
            {
              "version": "2.1.0",
              "runs": [
                {
                  "tool": {
                    "driver": {
                      "name": "TestScanner",
                      "rules": [
                        { "id": "R1", "defaultConfiguration": { "level": "error" } },
                        { "id": "R2" }
                      ]
                    }
                  },
                  "results": [
                    { "ruleId": "R1", "message": { "text": "from rule default" } },
                    { "ruleId": "R2", "message": { "text": "fallback to warning" } },
                    { "ruleId": "R1", "level": "note", "message": { "text": "explicit override" } }
                  ]
                }
              ]
            }
            """;

        var log = SarifReader.Read(Utf8(json), DefaultLimits);
        var results = Assert.Single(log.Runs).Results;

        Assert.Equal("error", results[0].Level);
        Assert.Equal("warning", results[1].Level);
        Assert.Equal("note", results[2].Level);
    }

    [Fact]
    public void Read_KindPass_SkipsResult()
    {
        const string json = """
            {
              "version": "2.1.0",
              "runs": [
                {
                  "tool": { "driver": { "name": "TestScanner" } },
                  "results": [
                    { "ruleId": "R1", "kind": "pass", "message": { "text": "ok" } },
                    { "ruleId": "R2", "kind": "informational", "message": { "text": "info" } },
                    { "ruleId": "R3", "kind": "fail", "message": { "text": "fail explicit" } },
                    { "ruleId": "R4", "message": { "text": "fail default" } }
                  ]
                }
              ]
            }
            """;

        var log = SarifReader.Read(Utf8(json), DefaultLimits);
        var run = Assert.Single(log.Runs);

        Assert.Equal(2, run.SkippedCount);
        Assert.Equal(2, run.Results.Count);
        Assert.Equal("R3", run.Results[0].RuleId);
        Assert.Equal("R4", run.Results[1].RuleId);
    }

    [Fact]
    public void Read_Markdown_IsDiscarded()
    {
        var log = SarifReader.Read(LoadFixture(Path.Combine("hostile", "markdown-xss.sarif")), DefaultLimits);

        var run = Assert.Single(log.Runs);
        var rule = Assert.Single(run.Rules);
        var result = Assert.Single(run.Results);

        Assert.Equal("Potential XSS payload", rule.ShortDescription);
        Assert.Equal("Description text", rule.FullDescription);
        Assert.Equal("Untrusted value: <img src=x onerror=alert(1)>", result.Message);
        Assert.DoesNotContain("<script", rule.ShortDescription ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<script", rule.FullDescription ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<script", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Read_LogicalLocationOnly_UsesName()
    {
        var log = SarifReader.Read(LoadFixture("websec-audit-basic.sarif"), DefaultLimits);

        var run = Assert.Single(log.Runs);
        Assert.Equal(2, run.Results.Count);
        Assert.Equal("https://demo.example.test/", run.Results[0].Location?.Uri);
        Assert.Null(run.Results[0].Location?.StartLine);
        Assert.Null(run.Results[0].Location?.StartColumn);
    }

    [Fact]
    public void Read_VersionNot210_ThrowsUnsupportedVersion()
    {
        var ex = Assert.Throws<SarifParseException>(() =>
            SarifReader.Read(LoadFixture(Path.Combine("hostile", "wrong-version.sarif")), DefaultLimits));

        Assert.Equal("unsupported-sarif-version", ex.Code);
    }

    [Fact]
    public void Read_Depth200_ThrowsMalformed()
    {
        var ex = Assert.Throws<SarifParseException>(() =>
            SarifReader.Read(LoadFixture(Path.Combine("hostile", "deep-nesting.sarif")), DefaultLimits));

        Assert.Equal("malformed-sarif", ex.Code);
    }

    [Fact]
    public void Read_11Runs_ThrowsTooManyRuns()
    {
        var ex = Assert.Throws<SarifParseException>(() =>
            SarifReader.Read(LoadFixture(Path.Combine("hostile", "too-many-runs.sarif")), DefaultLimits));

        Assert.Equal("too-many-runs", ex.Code);
    }

    [Fact]
    public void Read_20001Results_ThrowsTooManyResults()
    {
        var sb = new StringBuilder(capacity: 2_000_000);
        sb.Append("""{"version":"2.1.0","runs":[{"tool":{"driver":{"name":"Bulk"}},"results":[""");
        for (var i = 0; i < 20_001; i++)
        {
            if (i > 0)
            {
                sb.Append(',');
            }

            sb.Append("""{"ruleId":"R1","message":{"text":"x"}}""");
        }

        sb.Append("]}]}");

        var ex = Assert.Throws<SarifParseException>(() =>
            SarifReader.Read(Utf8(sb.ToString()), DefaultLimits));

        Assert.Equal("too-many-results", ex.Code);
    }

    [Fact]
    public void Read_5001Rules_ThrowsTooManyRules()
    {
        var sb = new StringBuilder(capacity: 256_000);
        sb.Append("""{"version":"2.1.0","runs":[{"tool":{"driver":{"name":"ManyRules","rules":[""");
        for (var i = 0; i < 5_001; i++)
        {
            if (i > 0)
            {
                sb.Append(',');
            }

            sb.Append("{\"id\":\"R").Append(i).Append("\"}");
        }

        sb.Append("]}},\"results\":[]}]}");

        var ex = Assert.Throws<SarifParseException>(() =>
            SarifReader.Read(Utf8(sb.ToString()), DefaultLimits));

        Assert.Equal("too-many-rules", ex.Code);
    }

    [Fact]
    public void Read_MissingToolName_Throws()
    {
        const string json = """
            {
              "version": "2.1.0",
              "runs": [
                {
                  "tool": { "driver": {} },
                  "results": []
                }
              ]
            }
            """;

        var ex = Assert.Throws<SarifParseException>(() => SarifReader.Read(Utf8(json), DefaultLimits));
        Assert.Equal("missing-tool-name", ex.Code);
    }

    [Fact]
    public void Read_ToolNameOnlyControlChars_ThrowsMissingToolName()
    {
        var json = """{"version":"2.1.0","runs":[{"tool":{"driver":{"name":"\u0001\u202e"}}}]}"""u8.ToArray();
        Assert.Equal("missing-tool-name", Assert.Throws<SarifParseException>(() => SarifReader.Read(json, new())).Code);
    }

    [Fact]
    public void Read_DriverRuleIdOnlyControlChars_ThrowsMalformed()
    {
        var json = """{"version":"2.1.0","runs":[{"tool":{"driver":{"name":"Test","rules":[{"id":"\u0001\u202e"}]}},"results":[]}]}"""u8.ToArray();
        Assert.Equal("malformed-sarif", Assert.Throws<SarifParseException>(() => SarifReader.Read(json, new())).Code);
    }

    [Fact]
    public void Read_RuleIdOnlyControlChars_FallsBackToRuleIndex()
    {
        var json = """{"version":"2.1.0","runs":[{"tool":{"driver":{"name":"Test","rules":[{"id":"R1"}]}},"results":[{"ruleId":"\u0001\u202e","ruleIndex":0,"message":{"text":"x"}}]}]}"""u8.ToArray();
        var log = SarifReader.Read(json, new());
        var result = Assert.Single(Assert.Single(log.Runs).Results);
        Assert.Equal("R1", result.RuleId);
    }

    [Fact]
    public void Read_RuleIdOnlyControlCharsWithoutRuleIndex_ThrowsResultWithoutRule()
    {
        var json = """{"version":"2.1.0","runs":[{"tool":{"driver":{"name":"Test"}},"results":[{"ruleId":"\u0001\u202e","message":{"text":"x"}}]}]}"""u8.ToArray();
        Assert.Equal("result-without-rule", Assert.Throws<SarifParseException>(() => SarifReader.Read(json, new())).Code);
    }

    [Fact]
    public void Read_NotJson_ThrowsMalformed()
    {
        var ex = Assert.Throws<SarifParseException>(() =>
            SarifReader.Read(LoadFixture(Path.Combine("hostile", "not-json.sarif")), DefaultLimits));

        Assert.Equal("malformed-sarif", ex.Code);
    }

    [Fact]
    public void Read_ResultWithoutRule_ThrowsResultWithoutRule()
    {
        var ex = Assert.Throws<SarifParseException>(() =>
            SarifReader.Read(LoadFixture(Path.Combine("hostile", "result-without-rule.sarif")), DefaultLimits));

        Assert.Equal("result-without-rule", ex.Code);
    }

    [Fact]
    public void Read_EmptyAndMissingResults_AreValid()
    {
        const string json = """
            {
              "version": "2.1.0",
              "runs": [
                { "tool": { "driver": { "name": "EmptyArr" } }, "results": [] },
                { "tool": { "driver": { "name": "MissingArr" } } }
              ]
            }
            """;

        var log = SarifReader.Read(Utf8(json), DefaultLimits);
        Assert.Equal(2, log.Runs.Count);
        Assert.Empty(log.Runs[0].Results);
        Assert.Empty(log.Runs[1].Results);
    }

    [Fact]
    public void Read_Utf8BomAtStart_ParsesSuccessfully()
    {
        var body = """{"version":"2.1.0","runs":[{"tool":{"driver":{"name":"BomTool"}},"results":[]}]}""";
        var bytes = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes(body)).ToArray();

        var log = SarifReader.Read(bytes, DefaultLimits);
        var run = Assert.Single(log.Runs);
        Assert.Equal("BomTool", run.ToolName);
    }

    [Fact]
    public void Read_TrailingComma_ThrowsMalformed()
    {
        const string json = """{"version":"2.1.0","runs":[],}""";

        var ex = Assert.Throws<SarifParseException>(() => SarifReader.Read(Utf8(json), DefaultLimits));
        Assert.Equal("malformed-sarif", ex.Code);
    }

    [Fact]
    public void Read_DuplicateVersionProperty_ThrowsMalformed()
    {
        const string json = """{"version":"9","version":"2.1.0","runs":[]}""";

        var ex = Assert.Throws<SarifParseException>(() => SarifReader.Read(Utf8(json), DefaultLimits));
        Assert.Equal("malformed-sarif", ex.Code);
    }

    [Fact]
    public void Read_LoneSurrogateInValue_ThrowsMalformed()
    {
        const string json = """{"version":"2.1.0","runs":[{"tool":{"driver":{"name":"Test"}},"results":[{"ruleId":"R1","message":{"text":"\ud800"}}]}]}""";

        var ex = Assert.Throws<SarifParseException>(() => SarifReader.Read(Utf8(json), DefaultLimits));
        Assert.Equal("malformed-sarif", ex.Code);
    }

    [Fact]
    public void Read_LoneSurrogateInFingerprintKey_ThrowsMalformed()
    {
        const string json = """{"version":"2.1.0","runs":[{"tool":{"driver":{"name":"Test"}},"results":[{"ruleId":"R1","message":{"text":"x"},"fingerprints":{"\ud800":"val"}}]}]}""";

        var ex = Assert.Throws<SarifParseException>(() => SarifReader.Read(Utf8(json), DefaultLimits));
        Assert.Equal("malformed-sarif", ex.Code);
    }

    [Fact]
    public void Read_RawInvalidUtf8Byte_ThrowsMalformed()
    {
        var prefix = """{"version":"2.1.0","runs":[{"tool":{"driver":{"name":"Test"}},"results":[{"ruleId":"R1","message":{"text":"bad"""u8.ToArray();
        var suffix = """"}}]}]}""""u8.ToArray();
        byte[] bytes = [.. prefix, 0xFF, .. suffix];

        var ex = Assert.Throws<SarifParseException>(() => SarifReader.Read(bytes, DefaultLimits));
        Assert.Equal("malformed-sarif", ex.Code);
    }

    [Fact]
    public void Read_SecuritySeverity_ParsesStringNumberAndRejectsOutOfRange()
    {
        const string json = """
            {
              "version": "2.1.0",
              "runs": [
                {
                  "tool": {
                    "driver": {
                      "name": "SevTool",
                      "rules": [
                        { "id": "R1", "properties": { "security-severity": "7.5" } },
                        { "id": "R2", "properties": { "security-severity": 9.1 } },
                        { "id": "R3", "properties": { "security-severity": "10.5" } },
                        { "id": "R4", "properties": { "security-severity": -1 } },
                        { "id": "R5", "properties": { "security-severity": "high" } }
                      ]
                    }
                  },
                  "results": []
                }
              ]
            }
            """;

        var rules = Assert.Single(SarifReader.Read(Utf8(json), DefaultLimits).Runs).Rules;

        Assert.Equal(7.5m, rules[0].SecuritySeverity);
        Assert.Equal(9.1m, rules[1].SecuritySeverity);
        Assert.Null(rules[2].SecuritySeverity);
        Assert.Null(rules[3].SecuritySeverity);
        Assert.Null(rules[4].SecuritySeverity);
    }

    [Fact]
    public void Read_TagsCappedAtTen()
    {
        const string json = """
            {
              "version": "2.1.0",
              "runs": [
                {
                  "tool": {
                    "driver": {
                      "name": "TagTool",
                      "rules": [
                        {
                          "id": "R1",
                          "properties": {
                            "tags": ["t1","t2","t3","t4","t5","t6","t7","t8","t9","t10","t11","t12"]
                          }
                        }
                      ]
                    }
                  },
                  "results": []
                }
              ]
            }
            """;

        var rule = Assert.Single(Assert.Single(SarifReader.Read(Utf8(json), DefaultLimits).Runs).Rules);
        Assert.Equal(10, rule.Tags.Count);
        Assert.Equal("t10", rule.Tags[^1]);
    }

    [Theory]
    [InlineData("semgrep-basic.sarif", 1, 2)]
    [InlineData("semgrep-logged-out.sarif", 1, 2)]
    [InlineData("trivy-basic.sarif", 1, 2)]
    [InlineData("codeql-basic.sarif", 1, 2)]
    [InlineData("websec-audit-basic.sarif", 1, 2)]
    [InlineData("no-fingerprints.sarif", 1, 1)]
    [InlineData("multi-run.sarif", 2, 2)]
    [InlineData("demo/run1.sarif", 1, 4)]
    [InlineData("demo/run2.sarif", 1, 3)]
    [InlineData("demo/run3.sarif", 1, 4)]
    public void Read_NonHostileFixtures_ReturnExpectedCounts(string fixture, int expectedRuns, int expectedTotalResults)
    {
        var log = SarifReader.Read(LoadFixture(fixture), DefaultLimits);

        Assert.Equal(expectedRuns, log.Runs.Count);
        Assert.Equal(expectedTotalResults, log.Runs.Sum(r => r.Results.Count));
    }

    [Fact]
    public void Read_ResultsAcrossRunsExceedCap_Throws()
    {
        var run = """{"tool":{"driver":{"name":"T"}},"results":[{"ruleId":"r"},{"ruleId":"r"}]}""";
        var json = Utf8($$"""{"version":"2.1.0","runs":[{{run}},{{run}}]}""");

        var ex = Assert.Throws<SarifParseException>(() => SarifReader.Read(json, new SarifLimits { MaxResults = 3 }));
        Assert.Equal("too-many-results", ex.Code);
    }

    [Fact]
    public void Read_JsonWithComments_SkipsComments()
    {
        const string json = """
            {
              /* block comment */
              "version": "2.1.0",
              "runs": [
                {
                  // line comment
                  "tool": { "driver": { "name": "CommentTool" } },
                  "results": [ { "ruleId": "R1", "message": { "text": "ok" } } ]
                }
              ]
            }
            """;

        var log = SarifReader.Read(Utf8(json), DefaultLimits);
        var run = Assert.Single(log.Runs);
        Assert.Equal("CommentTool", run.ToolName);
        Assert.Single(run.Results);
    }

    [Fact]
    public void Read_RunMetadata_ExtractsToolVersionUriAndExecutionSuccessful()
    {
        var semgrep = SarifReader.Read(LoadFixture("semgrep-basic.sarif"), DefaultLimits);
        var semgrepRun = Assert.Single(semgrep.Runs);
        Assert.Equal("1.95.0", semgrepRun.ToolVersion);
        Assert.Equal("https://semgrep.dev", semgrepRun.ToolUri);
        Assert.True(semgrepRun.ExecutionSuccessful);

        const string json = """
            {
              "version": "2.1.0",
              "runs": [
                {
                  "tool": { "driver": { "name": "ToolA", "version": "2.0.1", "informationUri": "https://example.test/tool" } },
                  "invocations": [ { "executionSuccessful": false } ]
                },
                {
                  "tool": { "driver": { "name": "ToolB" } }
                }
              ]
            }
            """;

        var log = SarifReader.Read(Utf8(json), DefaultLimits);
        Assert.Equal(2, log.Runs.Count);
        Assert.Equal("2.0.1", log.Runs[0].ToolVersion);
        Assert.Equal("https://example.test/tool", log.Runs[0].ToolUri);
        Assert.False(log.Runs[0].ExecutionSuccessful);
        Assert.Null(log.Runs[1].ToolVersion);
        Assert.Null(log.Runs[1].ToolUri);
        Assert.Null(log.Runs[1].ExecutionSuccessful);
    }
}
