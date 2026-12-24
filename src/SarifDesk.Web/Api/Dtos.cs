#pragma warning disable CS1591 // Wire DTO properties mirror API_CONTRACTS §4, which documents them.
using System.ComponentModel.DataAnnotations;
using SarifDesk.Core.Findings;
using SarifDesk.Data.Entities;

namespace SarifDesk.Web.Api;

/// <summary>Body of <c>POST /api/v1/projects</c>.</summary>
/// <param name="Slug">URL name: 2 to 63 characters, lower-case letters, digits and hyphens.</param>
/// <param name="Name">Display name, 1 to 100 characters.</param>
public sealed record ProjectCreate(
    [property: Required, RegularExpression("^[a-z0-9][a-z0-9-]{1,62}$")] string? Slug,
    [property: Required, StringLength(100, MinimumLength = 1)] string? Name);

/// <summary>A project.</summary>
public sealed record ProjectDto(Guid Id, string Slug, string Name, DateTime CreatedAt);

/// <summary>A project with finding counts by lifecycle status.</summary>
public sealed record ProjectSummary(
    Guid Id,
    string Slug,
    string Name,
    DateTime CreatedAt,
    int OpenCount,
    int NewCount,
    int RegressedCount,
    int FixedCount,
    DateTime? LastRunAt,
    IReadOnlyList<string> Tools);

/// <summary>The pagination envelope of every list route.</summary>
public sealed record Page<T>(IReadOnlyList<T> Items, [property: System.Text.Json.Serialization.JsonPropertyName("page")] int Number, int PageSize, int Total);

/// <summary>Lifecycle counts of one run.</summary>
public sealed record RunCounts(int Total, int New, int Fixed, int Regressed, int Skipped, int Duplicates);

/// <summary>One stored SARIF run.</summary>
public sealed record RunDto(
    Guid Id,
    string ProjectSlug,
    int RunIndex,
    string ToolName,
    string? ToolVersion,
    string? ToolUri,
    string? Commit,
    string? Branch,
    bool? ExecutionSuccessful,
    DateTime CreatedAt,
    RunCounts Counts)
{
    /// <summary>Maps the stored row to the wire shape.</summary>
    public static RunDto From(Run run, string projectSlug)
    {
        ArgumentNullException.ThrowIfNull(run);
        return new RunDto(
            run.Id,
            projectSlug,
            run.RunIndex,
            run.ToolName,
            run.ToolVersion,
            run.ToolUri,
            run.CommitSha,
            run.Branch,
            run.ExecutionSuccessful,
            run.CreatedAt.UtcDateTime,
            new RunCounts(run.TotalCount, run.NewCount, run.FixedCount, run.RegressedCount, run.SkippedCount, run.DuplicateCount));
    }
}

/// <summary>Response of an upload: one <see cref="RunDto"/> per SARIF run, in file order.</summary>
public sealed record IngestResult(bool Duplicate, IReadOnlyList<RunDto> Runs);

/// <summary>A finding as shown in lists. Status and triage are the current values.</summary>
public record FindingSummary
{
    /// <summary>Maps a stored row. Done in memory: EF cannot translate the UTC conversion reliably.</summary>
    public static FindingSummary From(Finding f)
    {
        ArgumentNullException.ThrowIfNull(f);
        return new FindingSummary
        {
            Id = f.Id,
            ToolName = f.ToolName,
            RuleId = f.RuleId,
            Title = f.Title,
            Level = f.Level,
            SecuritySeverity = f.SecuritySeverity,
            Status = f.Status,
            Triage = f.Triage,
            LocationUri = f.LocationUri,
            StartLine = f.StartLine,
            FirstSeenAt = f.FirstSeenAt.UtcDateTime,
            LastSeenAt = f.LastSeenAt.UtcDateTime,
        };
    }

    public Guid Id { get; init; }

    public string ToolName { get; init; } = string.Empty;

    public string RuleId { get; init; } = string.Empty;

    public string Title { get; init; } = string.Empty;

    public Level Level { get; init; }

    public decimal? SecuritySeverity { get; init; }

    public FindingStatus Status { get; init; }

    public TriageState Triage { get; init; }

    public string? LocationUri { get; init; }

    public int? StartLine { get; init; }

    public DateTime FirstSeenAt { get; init; }

    public DateTime LastSeenAt { get; init; }
}

/// <summary>A finding with its history.</summary>
public sealed record FindingDetail : FindingSummary
{
    public required string Fingerprint { get; init; }

    public string? HelpUri { get; init; }

    public required IReadOnlyList<string> Tags { get; init; }

    public required string LatestMessage { get; init; }

    public string? TriageNote { get; init; }

    public DateTime? TriagedAt { get; init; }

    public Guid FirstSeenRunId { get; init; }

    public Guid LastSeenRunId { get; init; }

    public Guid? FixedInRunId { get; init; }

    public required IReadOnlyList<OccurrenceDto> Occurrences { get; init; }
}

/// <summary>What one run said about a finding.</summary>
public sealed record OccurrenceDto(
    Guid RunId, DateTime RunCreatedAt, Level Level, string Message, string? LocationUri, int? StartLine, int? StartColumn);

/// <summary>Body of <c>PATCH /api/v1/findings/{findingId}/triage</c>. A missing or null note clears it.</summary>
public sealed record TriageUpdate(
    [property: Required, RegularExpression(
        "(?i)^(Untriaged|Confirmed|AcceptedRisk|FalsePositive)$",
        ErrorMessage = "Must be Untriaged, Confirmed, AcceptedRisk or FalsePositive.")]
    string? State,
    [property: StringLength(2000)] string? Note = null);

/// <summary>Findings that differ between two runs of the same project and tool.</summary>
public sealed record RunDiff(RunDto Base, RunDto Head, Page<FindingSummary> Introduced, Page<FindingSummary> Fixed, int UnchangedCount);

/// <summary>One run on the trend chart.</summary>
public sealed record TrendPoint(Guid RunId, DateTime CreatedAt, string ToolName, int Total, int New, int Fixed, int Regressed);
