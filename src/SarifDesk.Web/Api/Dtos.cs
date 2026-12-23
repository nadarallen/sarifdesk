using System.ComponentModel.DataAnnotations;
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
