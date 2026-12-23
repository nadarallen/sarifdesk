using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SarifDesk.Data;

namespace SarifDesk.Web.Api;

/// <summary>
/// Resolves the <c>{slug}</c> route value. A value that could never be a slug is not sent to the database,
/// which would reject some characters (for example NUL) with an error instead of "not found".
/// </summary>
public static partial class ProjectLookup
{
    /// <summary>The project ID, or null when there is no such project.</summary>
    public static async Task<Guid?> FindProjectIdAsync(
        this SarifDeskDbContext db, string slug, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        return SlugPattern().IsMatch(slug)
            ? await db.Projects.Where(p => p.Slug == slug).Select(p => (Guid?)p.Id).SingleOrDefaultAsync(cancellationToken)
            : null;
    }

    [GeneratedRegex(@"\A[a-z0-9][a-z0-9-]{1,62}\z")]
    private static partial Regex SlugPattern();
}
