using Microsoft.EntityFrameworkCore;
using SarifDesk.Core.Findings;
using SarifDesk.Data;
using SarifDesk.Data.Entities;
using SarifDesk.Web.Api;

namespace SarifDesk.Web.Application;

/// <summary>Filters for a project's findings (FR-009); an empty list means "any".</summary>
public sealed record FindingFilter(
    IReadOnlyList<FindingStatus> Statuses,
    IReadOnlyList<TriageState> Triage,
    IReadOnlyList<Level> Levels,
    string? Tool,
    string? Search);

/// <summary>
/// Read side for findings, shared by the API and (from M3) the dashboard.
/// </summary>
public sealed class FindingQueries(SarifDeskDbContext db)
{
    private const int MaxOccurrences = 50;

    /// <summary>One page of a project's findings, most severe first.</summary>
    public Task<Page<FindingSummary>> ListAsync(
        Guid projectId, FindingFilter filter, Paging paging, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var query = db.Findings.Where(f => f.ProjectId == projectId);
        if (filter.Statuses.Count > 0)
        {
            query = query.Where(f => filter.Statuses.Contains(f.Status));
        }

        if (filter.Triage.Count > 0)
        {
            query = query.Where(f => filter.Triage.Contains(f.Triage));
        }

        if (filter.Levels.Count > 0)
        {
            query = query.Where(f => filter.Levels.Contains(f.Level));
        }

        if (filter.Tool is not null)
        {
            query = query.Where(f => f.ToolName == filter.Tool);
        }

        if (!string.IsNullOrEmpty(filter.Search))
        {
            // The user's text is data, not a pattern: escape LIKE's wildcards and the escape character.
            var escaped = filter.Search
                .Replace("\\", "\\\\", StringComparison.Ordinal)
                .Replace("%", "\\%", StringComparison.Ordinal)
                .Replace("_", "\\_", StringComparison.Ordinal);
            var pattern = $"%{escaped}%";
            query = query.Where(f => EF.Functions.ILike(f.RuleId, pattern, "\\")
                || EF.Functions.ILike(f.Title, pattern, "\\")
                || (f.LocationUri != null && EF.Functions.ILike(f.LocationUri, pattern, "\\")));
        }

        return PageAsync(query, paging, cancellationToken);
    }

    /// <summary>Orders and pages any set of findings the same way.</summary>
    public static async Task<Page<FindingSummary>> PageAsync(
        IQueryable<Finding> query, Paging paging, CancellationToken cancellationToken)
    {
        var total = await query.CountAsync(cancellationToken);
        var findings = await query
            .AsNoTracking()
            .OrderBy(f => f.SecuritySeverity == null)
            .ThenByDescending(f => f.SecuritySeverity)
            .ThenByDescending(f => f.LastSeenAt)
            .ThenBy(f => f.Id)
            .Skip(paging.Skip)
            .Take(paging.Size)
            .ToListAsync(cancellationToken);
        return new Page<FindingSummary>(findings.Select(FindingSummary.From).ToList(), paging.Number, paging.Size, total);
    }

    /// <summary>A finding with its latest occurrences, newest first; null when unknown.</summary>
    public async Task<FindingDetail?> GetAsync(Guid findingId, CancellationToken cancellationToken)
    {
        var finding = await db.Findings.AsNoTracking().SingleOrDefaultAsync(f => f.Id == findingId, cancellationToken);
        if (finding is null)
        {
            return null;
        }

        var occurrences = await db.Occurrences.AsNoTracking()
            .Where(o => o.FindingId == findingId)
            .OrderByDescending(o => o.Run!.CreatedAt)
            .ThenByDescending(o => o.Run!.RunIndex)
            .ThenByDescending(o => o.RunId)
            .Take(MaxOccurrences)
            .Select(o => new { Occurrence = o, o.Run!.CreatedAt })
            .ToListAsync(cancellationToken);

        return new FindingDetail
        {
            Id = finding.Id,
            ToolName = finding.ToolName,
            RuleId = finding.RuleId,
            Title = finding.Title,
            Level = finding.Level,
            SecuritySeverity = finding.SecuritySeverity,
            Status = finding.Status,
            Triage = finding.Triage,
            LocationUri = finding.LocationUri,
            StartLine = finding.StartLine,
            FirstSeenAt = finding.FirstSeenAt.UtcDateTime,
            LastSeenAt = finding.LastSeenAt.UtcDateTime,
            Fingerprint = finding.Fingerprint,
            HelpUri = finding.HelpUri,
            Tags = finding.Tags,
            LatestMessage = finding.LatestMessage,
            TriageNote = finding.TriageNote,
            TriagedAt = finding.TriagedAt?.UtcDateTime,
            FirstSeenRunId = finding.FirstSeenRunId,
            LastSeenRunId = finding.LastSeenRunId,
            FixedInRunId = finding.FixedInRunId,
            Occurrences = occurrences.Select(row => new OccurrenceDto(
                row.Occurrence.RunId,
                row.CreatedAt.UtcDateTime,
                row.Occurrence.Level,
                row.Occurrence.Message,
                row.Occurrence.LocationUri,
                row.Occurrence.StartLine,
                row.Occurrence.StartColumn)).ToList(),
        };
    }
}
