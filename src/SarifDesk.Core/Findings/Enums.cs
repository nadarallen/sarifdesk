namespace SarifDesk.Core.Findings;

/// <summary>
/// Lifecycle status of a finding evaluated per project and tool across runs (FR-005).
/// </summary>
public enum FindingStatus
{
    /// <summary>First seen in the latest run.</summary>
    New,

    /// <summary>Seen in a previous run and still present.</summary>
    Open,

    /// <summary>Previously present but absent from the latest run.</summary>
    Fixed,

    /// <summary>Previously fixed and observed again in the latest run.</summary>
    Regressed
}

/// <summary>
/// Human triage disposition recorded independently of lifecycle status (FR-008).
/// </summary>
public enum TriageState
{
    /// <summary>Not yet reviewed.</summary>
    Untriaged,

    /// <summary>Verified as a genuine issue.</summary>
    Confirmed,

    /// <summary>Known issue accepted for business or operational reasons.</summary>
    AcceptedRisk,

    /// <summary>Scanner reported a finding that does not apply.</summary>
    FalsePositive
}

/// <summary>
/// SARIF result severity level.
/// </summary>
public enum Level
{
    /// <summary>High-severity failure level.</summary>
    Error,

    /// <summary>Default warning level.</summary>
    Warning,

    /// <summary>Low-severity informational note.</summary>
    Note,

    /// <summary>No severity assigned.</summary>
    None
}
