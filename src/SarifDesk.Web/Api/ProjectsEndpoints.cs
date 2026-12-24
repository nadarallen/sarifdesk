using Microsoft.EntityFrameworkCore;
using Npgsql;
using SarifDesk.Core.Findings;
using SarifDesk.Core.Text;
using SarifDesk.Data;
using SarifDesk.Data.Entities;
using SarifDesk.Web.Auth;

namespace SarifDesk.Web.Api;

/// <summary>
/// <c>/api/v1/projects</c> routes (FR-001).
/// </summary>
public static class ProjectsEndpoints
{
    /// <summary>Maps create, list and get.</summary>
    public static void MapProjects(this IEndpointRouteBuilder api)
    {
        api.MapPost("/projects", CreateAsync)
            .RequireAuthorization(ScopePolicies.Triage)
            .WithMetadata(JsonBodyLimit.Metadata)
            .Produces<ProjectDto>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge)
            .ProducesProblem(StatusCodes.Status415UnsupportedMediaType);
        api.MapGet("/projects", ListAsync)
            .RequireAuthorization(ScopePolicies.Read)
            .Produces<Page<ProjectSummary>>()
            .ProducesValidationProblem();
        api.MapGet("/projects/{slug}", GetAsync)
            .RequireAuthorization(ScopePolicies.Read)
            .Produces<ProjectSummary>()
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> CreateAsync(
        ProjectCreate body, SarifDeskDbContext db, TimeProvider time, CancellationToken cancellationToken)
    {
        // AddValidation has already checked presence, length and the slug pattern.
        var name = body.Name!;
        if (string.IsNullOrWhiteSpace(name) || name.Any(char.IsControl) || Sanitizer.Clean(name, name.Length) != name)
        {
            return Problems.Validation("name", "Must be visible text without control or bidirectional characters.");
        }

        var now = time.GetUtcNow();
        var project = new Project { Id = Guid.CreateVersion7(now), Slug = body.Slug!, Name = name, CreatedAt = now };
        db.Projects.Add(project);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Problems.Create(StatusCodes.Status409Conflict, "conflict", "Conflict", "A project with this slug already exists.");
        }

        return TypedResults.Created(
            $"/api/v1/projects/{project.Slug}",
            new ProjectDto(project.Id, project.Slug, project.Name, project.CreatedAt.UtcDateTime));
    }

    private static async Task<IResult> ListAsync(
        SarifDeskDbContext db, CancellationToken cancellationToken, string? page = null, string? pageSize = null)
    {
        var errors = new Dictionary<string, string[]>();
        var paging = Paging.Read(page, pageSize, errors);
        if (errors.Count > 0)
        {
            return Problems.Validation(errors);
        }

        var total = await db.Projects.CountAsync(cancellationToken);
        var projects = await db.Projects.AsNoTracking()
            .OrderBy(p => p.Slug).Skip(paging.Skip).Take(paging.Size)
            .ToListAsync(cancellationToken);
        var items = await SummariseAsync(db, projects, cancellationToken);
        return TypedResults.Ok(new Page<ProjectSummary>(items, paging.Number, paging.Size, total));
    }

    private static async Task<IResult> GetAsync(string slug, SarifDeskDbContext db, CancellationToken cancellationToken)
    {
        var projectId = await db.FindProjectIdAsync(slug, cancellationToken);
        var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(p => p.Id == projectId, cancellationToken);
        if (project is null)
        {
            return Problems.NotFound("Project not found.");
        }

        return TypedResults.Ok((await SummariseAsync(db, [project], cancellationToken))[0]);
    }

    private static async Task<List<ProjectSummary>> SummariseAsync(
        SarifDeskDbContext db, List<Project> projects, CancellationToken cancellationToken)
    {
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
}
