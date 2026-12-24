using Microsoft.EntityFrameworkCore;
using SarifDesk.Data;
using SarifDesk.Data.Entities;
using SarifDesk.Web.Api;

namespace SarifDesk.Web.Application;

/// <summary>Why a diff could not be produced, or the diff.</summary>
public sealed record DiffOutcome(RunDiff? Diff, bool NotComparable);

/// <summary>
/// Compares the occurrences of two runs of the same project and tool (FR-007).
/// </summary>
public sealed class DiffService(SarifDeskDbContext db)
{
    /// <summary>Both fields empty means one of the runs does not exist.</summary>
    public async Task<DiffOutcome> CompareAsync(Guid baseId, Guid headId, Paging paging, CancellationToken cancellationToken)
    {
        var runs = await db.Runs.AsNoTracking().Include(r => r.Project)
            .Where(r => r.Id == baseId || r.Id == headId)
            .ToListAsync(cancellationToken);
        Run? before = runs.SingleOrDefault(r => r.Id == baseId);
        Run? after = runs.SingleOrDefault(r => r.Id == headId);
        if (before is null || after is null)
        {
            return new DiffOutcome(null, false);
        }

        if (before.ProjectId != after.ProjectId || before.ToolName != after.ToolName)
        {
            return new DiffOutcome(null, true);
        }

        var inBase = db.Occurrences.Where(o => o.RunId == baseId);
        var inHead = db.Occurrences.Where(o => o.RunId == headId);
        var introduced = await FindingQueries.PageAsync(
            db.Findings.Where(f => inHead.Any(o => o.FindingId == f.Id) && !inBase.Any(o => o.FindingId == f.Id)),
            paging, cancellationToken);
        var gone = await FindingQueries.PageAsync(
            db.Findings.Where(f => inBase.Any(o => o.FindingId == f.Id) && !inHead.Any(o => o.FindingId == f.Id)),
            paging, cancellationToken);
        var unchanged = await inHead.CountAsync(h => inBase.Any(b => b.FindingId == h.FindingId), cancellationToken);

        return new DiffOutcome(
            new RunDiff(
                RunDto.From(before, before.Project!.Slug),
                RunDto.From(after, after.Project!.Slug),
                introduced,
                gone,
                unchanged),
            false);
    }
}
