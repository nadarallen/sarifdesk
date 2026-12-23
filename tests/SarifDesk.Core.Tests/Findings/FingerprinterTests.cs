using System.Text.RegularExpressions;
using SarifDesk.Core.Findings;
using SarifDesk.Core.Sarif;
using Xunit;

namespace SarifDesk.Core.Tests.Findings;

public sealed partial class FingerprinterTests
{
    [GeneratedRegex("^v1:[0-9a-f]{64}$")]
    private static partial Regex V1FingerprintPattern();

    private static SarifResult MakeResult(
        string message = "SQL injection risk",
        string? uri = "src/App.cs",
        int? startLine = 10,
        IReadOnlyDictionary<string, string>? fingerprints = null,
        IReadOnlyDictionary<string, string>? partialFingerprints = null)
        => new(
            "R1",
            "error",
            message,
            uri is null && startLine is null ? null : new SarifLocation(uri, startLine, 1),
            fingerprints ?? new Dictionary<string, string>(),
            partialFingerprints ?? new Dictionary<string, string>());

    [Fact]
    public void Compute_SameInputs_SameValue()
    {
        var r1 = MakeResult(fingerprints: new Dictionary<string, string> { ["k"] = "v" });
        var r2 = MakeResult(fingerprints: new Dictionary<string, string> { ["k"] = "v" });

        Assert.Equal(Fingerprinter.Compute("Semgrep OSS", "R1", r1), Fingerprinter.Compute("Semgrep OSS", "R1", r2));
    }

    [Fact]
    public void Compute_FingerprintsKeyOrder_DoesNotMatter()
    {
        var r1 = MakeResult(fingerprints: new Dictionary<string, string>
        {
            ["a"] = "1",
            ["b"] = "2"
        });
        var r2 = MakeResult(fingerprints: new Dictionary<string, string>
        {
            ["b"] = "2",
            ["a"] = "1"
        });

        Assert.Equal(Fingerprinter.Compute("Tool", "R1", r1), Fingerprinter.Compute("Tool", "R1", r2));
    }

    [Fact]
    public void Compute_KeysEqualAfterCleaning_OrderDoesNotMatter()
    {
        var r1 = MakeResult(fingerprints: new Dictionary<string, string>
        {
            ["a"] = "1",
            ["a\u0001"] = "2"
        });
        var r2 = MakeResult(fingerprints: new Dictionary<string, string>
        {
            ["a\u0001"] = "2",
            ["a"] = "1"
        });

        Assert.Equal(Fingerprinter.Compute("T", "r", r1), Fingerprinter.Compute("T", "r", r2));
    }

    [Fact]
    public void Compute_PrefersFingerprintsOverPartial()
    {
        var both = MakeResult(
            fingerprints: new Dictionary<string, string> { ["fp1"] = "abc" },
            partialFingerprints: new Dictionary<string, string> { ["pfp1"] = "xyz" });
        var fpOnly = MakeResult(
            fingerprints: new Dictionary<string, string> { ["fp1"] = "abc" });
        var pfpOnly = MakeResult(
            partialFingerprints: new Dictionary<string, string> { ["pfp1"] = "xyz" });

        var fpHash = Fingerprinter.Compute("Tool", "R1", both);
        Assert.Equal(Fingerprinter.Compute("Tool", "R1", fpOnly), fpHash);
        Assert.NotEqual(Fingerprinter.Compute("Tool", "R1", pfpOnly), fpHash);
    }

    [Fact]
    public void Compute_Fallback_IgnoresLineNumbers()
    {
        var line10 = MakeResult(message: "Bad  call\n\tline  42", uri: "src/Service.cs", startLine: 10);
        var line99 = MakeResult(message: "Bad call line 42", uri: "src/Service.cs", startLine: 99);

        Assert.Equal(
            Fingerprinter.Compute("Minimal", "R1", line10),
            Fingerprinter.Compute("Minimal", "R1", line99));
    }

    [Fact]
    public void Compute_Fallback_BackslashAndDotSlash_Normalised()
    {
        var win = MakeResult(uri: @".\src\Orders\Order.cs");
        var unix = MakeResult(uri: "src/Orders/Order.cs");

        Assert.Equal(
            Fingerprinter.Compute("Minimal", "R1", win),
            Fingerprinter.Compute("Minimal", "R1", unix));
    }

    [Fact]
    public void Compute_DifferentTool_DifferentValue()
    {
        var result = MakeResult(fingerprints: new Dictionary<string, string> { ["id"] = "same" });

        Assert.NotEqual(
            Fingerprinter.Compute("Semgrep OSS", "R1", result),
            Fingerprinter.Compute("Trivy", "R1", result));
    }

    [Fact]
    public void Compute_Format_IsV1Prefix64Hex()
    {
        var fp = Fingerprinter.Compute("Tool", "R1", MakeResult());

        Assert.Matches(V1FingerprintPattern(), fp);
    }

    [Fact]
    public void Compute_KnownVector_MatchesExpected()
    {
        // Preimage: "Semgrep OSS\ndemo.sqli\nfp\nmatchBasedId/v1=sg-demo-0001"
        var result = MakeResult(
            fingerprints: new Dictionary<string, string> { ["matchBasedId/v1"] = "sg-demo-0001" });

        var fp = Fingerprinter.Compute("Semgrep OSS", "demo.sqli", result);

        Assert.Equal("v1:6bdb840190131a0518baf35ca7a86ed816090288672a69f3a17069c6582b738f", fp);
    }

    [Fact]
    public void Compute_RequiresLoginFingerprints_IgnoredAndDifferentFilesProduceDifferentValues()
    {
        var first = MakeResult(
            message: "SQL injection risk",
            uri: "src/Orders/OrderRepository.cs",
            fingerprints: new Dictionary<string, string> { ["matchBasedId/v1"] = "requires login" });
        var second = MakeResult(
            message: "SQL injection risk",
            uri: "src/Customers/CustomerRepository.cs",
            fingerprints: new Dictionary<string, string> { ["matchBasedId/v1"] = "requires login" });

        var fp1 = Fingerprinter.Compute("Semgrep OSS", "csharp.lang.security.sqli-string-format", first);
        var fp2 = Fingerprinter.Compute("Semgrep OSS", "csharp.lang.security.sqli-string-format", second);

        Assert.NotEqual(fp1, fp2);
    }

    [Fact]
    public void Compute_BlankAndRequiresLoginFingerprints_UsesNextSource()
    {
        var ignoredFpWithValidPfp = MakeResult(
            fingerprints: new Dictionary<string, string>
            {
                ["empty"] = "   ",
                ["gated"] = "requires login"
            },
            partialFingerprints: new Dictionary<string, string> { ["primaryLocationLineHash"] = "abc123" });
        var pfpOnly = MakeResult(
            partialFingerprints: new Dictionary<string, string> { ["primaryLocationLineHash"] = "abc123" });

        Assert.Equal(
            Fingerprinter.Compute("Semgrep OSS", "R1", pfpOnly),
            Fingerprinter.Compute("Semgrep OSS", "R1", ignoredFpWithValidPfp));
    }

    [Fact]
    public void Compute_KnownVector_MultipleKeys_MatchesAscendingOrdinalOrder()
    {
        // Preimage: "Tool\nR1\nfp\na=1\nb=2"
        var result = MakeResult(fingerprints: new Dictionary<string, string>
        {
            ["b"] = "2",
            ["a"] = "1"
        });

        var fp = Fingerprinter.Compute("Tool", "R1", result);

        Assert.Equal("v1:f7a3fc4f6596ecc18b16888ba0ea3c254432d03475986e73175774e9005e584e", fp);
    }

    [Fact]
    public void Compute_ToolNameWithControlOrOver255_CleanedBeforeHashing()
    {
        var result = MakeResult(fingerprints: new Dictionary<string, string> { ["k"] = "v" });

        Assert.Equal(
            Fingerprinter.Compute("Tool", "R1", result),
            Fingerprinter.Compute("Tool\u0001\u202e", "R1", result));
        Assert.Equal(
            Fingerprinter.Compute(new string('T', 254) + "\u2026", "R1", result),
            Fingerprinter.Compute(new string('T', 260), "R1", result));
    }

    [Fact]
    public void Compute_FallbackMessageOver1024_CappedAt1024BeforeHashing()
    {
        var overCapA = MakeResult(message: new string('m', 1025) + "A");
        var overCapB = MakeResult(message: new string('m', 1025) + "B");
        var exactCapped = MakeResult(message: new string('m', 1023) + "\u2026");

        var fpA = Fingerprinter.Compute("Tool", "R1", overCapA);
        Assert.Equal(fpA, Fingerprinter.Compute("Tool", "R1", overCapB));
        Assert.Equal(Fingerprinter.Compute("Tool", "R1", exactCapped), fpA);
    }
}
