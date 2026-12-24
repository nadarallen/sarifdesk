using SarifDesk.Core.Findings;
using SarifDesk.Core.Sarif;
using Xunit;

namespace SarifDesk.Core.Tests.Findings;

public sealed class LifecycleTests
{
    [Theory]
    [InlineData(null, true, FindingStatus.New, 1, 0, 0, 0)]
    [InlineData(FindingStatus.New, true, FindingStatus.Open, 0, 1, 0, 0)]
    [InlineData(FindingStatus.Open, true, FindingStatus.Open, 0, 1, 0, 0)]
    [InlineData(FindingStatus.Regressed, true, FindingStatus.Open, 0, 1, 0, 0)]
    [InlineData(FindingStatus.Fixed, true, FindingStatus.Regressed, 0, 0, 0, 1)]
    [InlineData(FindingStatus.New, false, FindingStatus.Fixed, 0, 0, 1, 0)]
    [InlineData(FindingStatus.Open, false, FindingStatus.Fixed, 0, 0, 1, 0)]
    [InlineData(FindingStatus.Regressed, false, FindingStatus.Fixed, 0, 0, 1, 0)]
    [InlineData(FindingStatus.Fixed, false, FindingStatus.Fixed, 0, 0, 0, 0)]
    public void Apply_TransitionTable_MatchesSpecification(
        FindingStatus? previous,
        bool inCurrent,
        FindingStatus expectedStatus,
        int expectedNew,
        int expectedUnchanged,
        int expectedFixed,
        int expectedRegressed)
    {
        var existing = previous is null
            ? new Dictionary<string, FindingStatus>()
            : new Dictionary<string, FindingStatus> { ["fp1"] = previous.Value };
        var current = inCurrent
            ? new HashSet<string>(StringComparer.Ordinal) { "fp1" }
            : new HashSet<string>(StringComparer.Ordinal);

        var result = Lifecycle.Apply(existing, current);

        Assert.Equal(expectedStatus, result.Statuses["fp1"]);
        Assert.Equal(expectedNew, result.NewCount);
        Assert.Equal(expectedUnchanged, result.UnchangedCount);
        Assert.Equal(expectedFixed, result.FixedCount);
        Assert.Equal(expectedRegressed, result.RegressedCount);
    }

    [Fact]
    public void Apply_EmptyRun_FixesAllActive()
    {
        var existing = new Dictionary<string, FindingStatus>(StringComparer.Ordinal)
        {
            ["fp-new"] = FindingStatus.New,
            ["fp-open"] = FindingStatus.Open,
            ["fp-regressed"] = FindingStatus.Regressed,
            ["fp-already-fixed"] = FindingStatus.Fixed
        };

        var result = Lifecycle.Apply(existing, new HashSet<string>(StringComparer.Ordinal));

        Assert.All(result.Statuses.Values, status => Assert.Equal(FindingStatus.Fixed, status));
        Assert.Equal(0, result.NewCount);
        Assert.Equal(0, result.UnchangedCount);
        Assert.Equal(3, result.FixedCount);
        Assert.Equal(0, result.RegressedCount);
    }

    [Fact]
    public void Apply_FirstRun_AllNew()
    {
        var current = new HashSet<string>(StringComparer.Ordinal) { "fp1", "fp2", "fp3" };

        var result = Lifecycle.Apply(new Dictionary<string, FindingStatus>(), current);

        Assert.Equal(3, result.Statuses.Count);
        Assert.All(result.Statuses.Values, status => Assert.Equal(FindingStatus.New, status));
        Assert.Equal(3, result.NewCount);
        Assert.Equal(0, result.UnchangedCount);
        Assert.Equal(0, result.FixedCount);
        Assert.Equal(0, result.RegressedCount);
    }

    [Fact]
    public void Apply_ThreeRunDemoSequence_MatchesExpectedCounts()
    {
        var limits = new SarifLimits();
        var run1 = ReadFingerprints("demo/run1.sarif", limits);
        var run2 = ReadFingerprints("demo/run2.sarif", limits);
        var run3 = ReadFingerprints("demo/run3.sarif", limits);

        var step1 = Lifecycle.Apply(new Dictionary<string, FindingStatus>(), run1);
        Assert.Equal((4, 0, 0, 0), (step1.NewCount, step1.UnchangedCount, step1.FixedCount, step1.RegressedCount));

        var step2 = Lifecycle.Apply(step1.Statuses, run2);
        Assert.Equal((1, 2, 2, 0), (step2.NewCount, step2.UnchangedCount, step2.FixedCount, step2.RegressedCount));

        var step3 = Lifecycle.Apply(step2.Statuses, run3);
        Assert.Equal((0, 3, 0, 1), (step3.NewCount, step3.UnchangedCount, step3.FixedCount, step3.RegressedCount));
    }

    private static HashSet<string> ReadFingerprints(string relativePath, SarifLimits limits)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "fixtures", "sarif", relativePath);
        var log = SarifReader.Read(File.ReadAllBytes(path), limits);
        var run = Assert.Single(log.Runs);

        return run.Results
            .Select(r => Fingerprinter.Compute(run.ToolName, r.RuleId, r))
            .ToHashSet(StringComparer.Ordinal);
    }

    [Theory]
    [InlineData(FindingStatus.New)]
    [InlineData(FindingStatus.Open)]
    [InlineData(FindingStatus.Regressed)]
    [InlineData(FindingStatus.Fixed)]
    public void Apply_AbsentWithoutClosing_KeepsStatus(FindingStatus previous)
    {
        var result = Lifecycle.Apply(
            new Dictionary<string, FindingStatus> { ["a"] = previous }, new HashSet<string>(), closeAbsent: false);

        Assert.Equal(previous, result.Statuses["a"]);
        Assert.Equal(0, result.FixedCount);
    }
}
