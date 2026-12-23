using System.ComponentModel.DataAnnotations;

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
