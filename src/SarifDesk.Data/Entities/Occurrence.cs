using SarifDesk.Core.Findings;

namespace SarifDesk.Data.Entities;

/// <summary>
/// What one run said about one finding, kept so history and diffs are reproducible (FR-006).
/// </summary>
public sealed class Occurrence
{
    /// <summary>Run that reported the finding.</summary>
    public Guid RunId { get; set; }

    /// <summary>Navigation to the run.</summary>
    public Run? Run { get; set; }

    /// <summary>The finding.</summary>
    public Guid FindingId { get; set; }

    /// <summary>Navigation to the finding.</summary>
    public Finding? Finding { get; set; }

    /// <summary>Level in this run.</summary>
    public Level Level { get; set; }

    /// <summary>Message in this run.</summary>
    public required string Message { get; set; }

    /// <summary>Display-only location.</summary>
    public string? LocationUri { get; set; }

    /// <summary>Line number.</summary>
    public int? StartLine { get; set; }

    /// <summary>Column number.</summary>
    public int? StartColumn { get; set; }
}
