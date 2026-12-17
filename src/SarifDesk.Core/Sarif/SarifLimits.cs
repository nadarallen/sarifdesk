namespace SarifDesk.Core.Sarif;

/// <summary>
/// Structural and count limits enforced while reading untrusted SARIF payloads (SEC-002).
/// </summary>
public sealed class SarifLimits
{
    /// <summary>Maximum allowed JSON nesting depth.</summary>
    public int MaxDepth { get; init; } = 64;

    /// <summary>Maximum allowed runs per SARIF log.</summary>
    public int MaxRuns { get; init; } = 10;

    /// <summary>Maximum total results allowed across all runs in a single SARIF log.</summary>
    public int MaxResults { get; init; } = 20_000;

    /// <summary>Maximum rules allowed per run.</summary>
    public int MaxRulesPerRun { get; init; } = 5_000;
}
