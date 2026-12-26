using Microsoft.EntityFrameworkCore;
using SarifDesk.Core.Findings;
using SarifDesk.Data;
using SarifDesk.Data.Entities;
using SarifDesk.Web.Api;

namespace SarifDesk.Web.Application;

/// <summary>
/// Read side for projects and their status counts, shared by the API and the dashboard.
/// </summary>
public sealed class ProjectQueries(SarifDeskDbContext db)
{
    /// <summary>One page of projects ordered by slug.</summary>
    public async Task<Page<ProjectSummary>> ListAsync(Paging paging, CancellationToken cancellationToken)
    {
        var total = await db.Projects.CountAsync(cancellationToken);
        var projects = await db.Projects.AsNoTracking()
            .OrderBy(p => p.Slug)
            .Skip(paging.Skip)
            .Take(paging.Size)
            .ToListAsync(cancellationToken);
        var items = await SummariseAsync(projects, cancellationToken);
        return new Page<ProjectSummary>(items, paging.Number, paging.Size, total);
    }

    /// <summary>One project by slug, or null when unknown or malformed.</summary>
    public async Task<ProjectSummary?> GetAsync(string slug, CancellationToken cancellationToken)
    {
        if (await db.FindProjectIdAsync(slug, cancellationToken) is not { } projectId)
        {
            return null;
        }

        var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(p => p.Id == projectId, cancellationToken);
        if (project is null)
        {
            return null;
        }

        return (await SummariseAsync([project], cancellationToken))[0];
    }

    /// <summary>One page of a project's runs, newest first.</summary>
    public async Task<Page<RunDto>> ListRunsAsync(
        Guid projectId, string slug, string? toolName, Paging paging, CancellationToken cancellationToken)
    {
        var query = db.Runs.AsNoTracking()
            .Where(r => r.ProjectId == projectId && (toolName == null || r.ToolName == toolName));
        var total = await query.CountAsync(cancellationToken);
        var runs = await query
            .OrderByDescending(r => r.CreatedAt)
            .ThenByDescending(r => r.RunIndex)
            .ThenByDescending(r => r.Id)
            .Skip(paging.Skip)
            .Take(paging.Size)
            .ToListAsync(cancellationToken);
        return new Page<RunDto>(
            runs.Select(r => RunDto.From(r, slug)).ToList(), paging.Number, paging.Size, total);
    }

    private async Task<List<ProjectSummary>> SummariseAsync(List<Project> projects, CancellationToken cancellationToken)
    {
        if (projects.Count == 0)
        {
            return [];
        }

        var ids = projects.Select(p => p.Id).ToList();
        var counts = await db.Findings
            .Where(f => ids.Contains(f.ProjectId))
            .GroupBy(f => new { f.ProjectId, f.Status })
            .Select(g => new { g.Key.ProjectId, g.Key.Status, Count = g.Count() })
            .ToListAsync(cancellationToken);
        var tools = await db.Runs
            .Where(r => ids.Contains(r.ProjectId))
            .GroupBy(r => new { r.ProjectId, r.ToolName })
            .Select(g => new { g.Key.ProjectId, g.Key.ToolName, LastRunAt = g.Max(r => r.CreatedAt) })
            .ToListAsync(cancellationToken);

        return projects.Select(project =>
        {
            int Count(FindingStatus status) =>
                counts.SingleOrDefault(c => c.ProjectId == project.Id && c.Status == status)?.Count ?? 0;

            var own = tools.Where(t => t.ProjectId == project.Id).ToList();
            return new ProjectSummary(
                project.Id,
                project.Slug,
                project.Name,
                project.CreatedAt.UtcDateTime,
                Count(FindingStatus.Open),
                Count(FindingStatus.New),
                Count(FindingStatus.Regressed),
                Count(FindingStatus.Fixed),
                own.Count == 0 ? null : own.Max(t => t.LastRunAt).UtcDateTime,
                own.Select(t => t.ToolName).Order(StringComparer.Ordinal).ToList());
        }).ToList();
    }

    /// <summary>Returns whether both run IDs belong to the given project.</summary>
    public async Task<bool> RunsBelongToProjectAsync(Guid projectId, Guid baseId, Guid headId, CancellationToken cancellationToken)
    {
        var expected = baseId == headId ? 1 : 2;
        var found = await db.Runs
            .AsNoTracking()
            .CountAsync(r => r.ProjectId == projectId && (r.Id == baseId || r.Id == headId), cancellationToken);
        return found == expected;
    }

    /// <summary>The newest <paramref name="limit"/> runs for a project, returned oldest first for charting.</summary>
    public async Task<IReadOnlyList<TrendPoint>> GetTrendAsync(
        Guid projectId, string? toolName, int limit, CancellationToken cancellationToken)
    {
        var runs = await db.Runs.AsNoTracking()
            .Where(r => r.ProjectId == projectId && (toolName == null || r.ToolName == toolName))
            .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.RunIndex).ThenByDescending(r => r.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);
        runs.Reverse();
        return runs
            .Select(r => new TrendPoint(
                r.Id, r.CreatedAt.UtcDateTime, r.ToolName, r.TotalCount, r.NewCount, r.FixedCount, r.RegressedCount))
            .ToList();
    }

    /// <summary>Returns the tool name of the most recent run for a project, or null if none.</summary>
    public Task<string?> GetNewestToolAsync(Guid projectId, CancellationToken cancellationToken) =>
        db.Runs.AsNoTracking()
            .Where(r => r.ProjectId == projectId)
            .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.RunIndex).ThenByDescending(r => r.Id)
            .Select(r => r.ToolName)
            .FirstOrDefaultAsync(cancellationToken);
}
