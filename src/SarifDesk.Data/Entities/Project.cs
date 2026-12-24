namespace SarifDesk.Data.Entities;

/// <summary>
/// A named container for runs and findings, addressed in URLs by its slug (FR-001).
/// </summary>
public sealed class Project
{
    /// <summary>Time-ordered (version 7) identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Unique URL-safe name.</summary>
    public required string Slug { get; set; }

    /// <summary>Human-readable name.</summary>
    public required string Name { get; set; }

    /// <summary>Creation time (UTC).</summary>
    public DateTimeOffset CreatedAt { get; set; }
}
