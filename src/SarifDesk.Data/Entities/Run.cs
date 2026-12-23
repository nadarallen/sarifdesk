namespace SarifDesk.Data.Entities;

/// <summary>
/// One stored SARIF <c>run</c> with the lifecycle counts computed at ingest time (FR-002).
/// </summary>
public sealed class Run
{
    /// <summary>Time-ordered identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Owning project.</summary>
    public Guid ProjectId { get; set; }

    /// <summary>Navigation to the owning project.</summary>
    public Project? Project { get; set; }

    /// <summary>Position of this run inside the uploaded log.</summary>
    public int RunIndex { get; set; }

    /// <summary>Sanitised scanner name.</summary>
    public required string ToolName { get; set; }

    /// <summary>Sanitised scanner version.</summary>
    public string? ToolVersion { get; set; }

    /// <summary>Sanitised scanner information URI (display only).</summary>
    public string? ToolUri { get; set; }

    /// <summary>Commit supplied by the uploader.</summary>
    public string? CommitSha { get; set; }

    /// <summary>Branch supplied by the uploader.</summary>
    public string? Branch { get; set; }

    /// <summary>The scanner's own success flag.</summary>
    public bool? ExecutionSuccessful { get; set; }

    /// <summary>SHA-256 of the uploaded bytes, used to detect repeat uploads (FR-011).</summary>
    public required string ContentSha256 { get; set; }

    /// <summary>Distinct findings reported by this run.</summary>
    public int TotalCount { get; set; }

    /// <summary>Findings first seen in this run.</summary>
    public int NewCount { get; set; }

    /// <summary>Findings that disappeared in this run.</summary>
    public int FixedCount { get; set; }

    /// <summary>Previously fixed findings that came back.</summary>
    public int RegressedCount { get; set; }

    /// <summary>Results skipped because their <c>kind</c> was not <c>fail</c>.</summary>
    public int SkippedCount { get; set; }

    /// <summary>Results dropped because another result had the same fingerprint.</summary>
    public int DuplicateCount { get; set; }

    /// <summary>Upload time (UTC).</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>API key that uploaded the run.</summary>
    public Guid UploadedByKeyId { get; set; }
}
