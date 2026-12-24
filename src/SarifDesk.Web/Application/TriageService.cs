using Microsoft.EntityFrameworkCore;
using SarifDesk.Core.Findings;
using SarifDesk.Core.Text;
using SarifDesk.Data;

namespace SarifDesk.Web.Application;

/// <summary>
/// Records a human decision about a finding (FR-008). Lifecycle status is never touched here.
/// </summary>
public sealed class TriageService(SarifDeskDbContext db, TimeProvider time)
{
    private const int MaxNoteChars = 2000;

    /// <summary>Returns false when the finding does not exist. The caller has already validated the note length.</summary>
    public async Task<bool> UpdateAsync(
        Guid findingId, TriageState state, string? note, Guid keyId, CancellationToken cancellationToken)
    {
        var finding = await db.Findings.SingleOrDefaultAsync(f => f.Id == findingId, cancellationToken);
        if (finding is null)
        {
            return false;
        }

        var cleaned = Sanitizer.CleanOrNull(note, MaxNoteChars);
        finding.Triage = state;
        finding.TriageNote = string.IsNullOrEmpty(cleaned) ? null : cleaned;
        finding.TriagedAt = time.GetUtcNow();
        finding.TriagedByKeyId = keyId;

        // EF updates only the changed columns, so this cannot undo a concurrent ingest.
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }
}
