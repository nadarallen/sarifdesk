namespace SarifDesk.Core.Sarif;

/// <summary>
/// Subset representation of a parsed SARIF 2.1.0 log. Strings are raw; callers must sanitise before storage or display.
/// </summary>
public sealed record SarifLog(IReadOnlyList<SarifRun> Runs);

/// <summary>
/// A single scanner run extracted from <c>runs[]</c>.
/// </summary>
public sealed record SarifRun(
    string ToolName,
    string? ToolVersion,
    string? ToolUri,
    bool? ExecutionSuccessful,
    IReadOnlyList<SarifRule> Rules,
    IReadOnlyList<SarifResult> Results,
    int SkippedCount);

/// <summary>
/// Rule metadata from <c>runs[].tool.driver.rules[]</c> needed for finding titles, links, and severity.
/// </summary>
public sealed record SarifRule(
    string Id,
    string? Name,
    string? ShortDescription,
    string? FullDescription,
    string? HelpUri,
    string? DefaultLevel,
    decimal? SecuritySeverity,
    IReadOnlyList<string> Tags);

/// <summary>
/// A single finding reported by a tool within a run.
/// </summary>
public sealed record SarifResult(
    string RuleId,
    string Level,
    string Message,
    SarifLocation? Location,
    IReadOnlyDictionary<string, string> Fingerprints,
    IReadOnlyDictionary<string, string> PartialFingerprints);

/// <summary>
/// Display-only location extracted from the first physical or logical location on a result.
/// </summary>
public sealed record SarifLocation(
    string? Uri,
    int? StartLine,
    int? StartColumn);
