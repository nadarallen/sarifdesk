using SarifDesk.Core.Findings;

namespace SarifDesk.Data.Entities;

/// <summary>
/// One issue tracked across runs, identified by (project, tool, fingerprint) (FR-004, FR-005).
/// </summary>
public sealed class Finding
{
    /// <summary>Time-ordered identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Owning project.</summary>
    public Guid ProjectId { get; set; }

    /// <summary>Scanner that reports this finding.</summary>
    public required string ToolName { get; set; }

    /// <summary>Stable <c>v1:</c> fingerprint.</summary>
    public required string Fingerprint { get; set; }

    /// <summary>Scanner rule identifier.</summary>
    public required string RuleId { get; set; }

    /// <summary>Short title taken from the rule.</summary>
    public required string Title { get; set; }

    /// <summary>Rule help URI (display only until vetted).</summary>
    public string? HelpUri { get; set; }

    /// <summary>Rule severity from 0.0 to 10.0.</summary>
    public decimal? SecuritySeverity { get; set; }

    /// <summary>Rule tags.</summary>
    public List<string> Tags { get; set; } = [];

    /// <summary>Level reported by the latest run that saw the finding.</summary>
    public Level Level { get; set; }

    /// <summary>Message reported by the latest run that saw the finding.</summary>
    public required string LatestMessage { get; set; }

    /// <summary>Display-only location.</summary>
    public string? LocationUri { get; set; }

    /// <summary>Display-only line number.</summary>
    public int? StartLine { get; set; }

    /// <summary>Lifecycle status.</summary>
    public FindingStatus Status { get; set; }

    /// <summary>Human disposition; independent of <see cref="Status"/>.</summary>
    public TriageState Triage { get; set; } = TriageState.Untriaged;

    /// <summary>Plain-text triage note.</summary>
    public string? TriageNote { get; set; }

    /// <summary>When the finding was last triaged.</summary>
    public DateTimeOffset? TriagedAt { get; set; }

    /// <summary>API key that last triaged the finding.</summary>
    public Guid? TriagedByKeyId { get; set; }

    /// <summary>Run that first reported the finding.</summary>
    public Guid FirstSeenRunId { get; set; }

    /// <summary>Latest run that reported the finding.</summary>
    public Guid LastSeenRunId { get; set; }

    /// <summary>Run in which the finding disappeared, while it stays fixed.</summary>
    public Guid? FixedInRunId { get; set; }

    /// <summary>Time of the first sighting.</summary>
    public DateTimeOffset FirstSeenAt { get; set; }

    /// <summary>Time of the latest sighting.</summary>
    public DateTimeOffset LastSeenAt { get; set; }
}
