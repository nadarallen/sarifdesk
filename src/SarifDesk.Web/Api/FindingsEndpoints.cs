using System.Security.Claims;
using SarifDesk.Core.Findings;
using SarifDesk.Data;
using SarifDesk.Web.Application;
using SarifDesk.Web.Auth;

namespace SarifDesk.Web.Api;

/// <summary>
/// Finding list, detail and triage routes (FR-008, FR-009).
/// </summary>
public static class FindingsEndpoints
{
    private const int MaxSearchChars = 100;
    private const int MaxToolChars = 255;

    /// <summary>Maps the finding routes.</summary>
    public static void MapFindings(this IEndpointRouteBuilder api)
    {
        api.MapGet("/projects/{slug}/findings", ListAsync)
            .RequireAuthorization(ScopePolicies.Read)
            .Produces<Page<FindingSummary>>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);
        api.MapGet("/findings/{findingId:guid}", GetAsync)
            .RequireAuthorization(ScopePolicies.Read)
            .Produces<FindingDetail>()
            .ProducesProblem(StatusCodes.Status404NotFound);
        api.MapPatch("/findings/{findingId:guid}/triage", TriageAsync)
            .RequireAuthorization(ScopePolicies.Triage)
            .WithMetadata(JsonBodyLimit.Metadata)
            .Produces<FindingDetail>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge)
            .ProducesProblem(StatusCodes.Status415UnsupportedMediaType);
    }

    private static async Task<IResult> ListAsync(
        string slug,
        SarifDeskDbContext db,
        FindingQueries queries,
        CancellationToken cancellationToken,
        string[]? status = null,
        string[]? triage = null,
        string[]? level = null,
        string? tool = null,
        string? q = null,
        string? page = null,
        string? pageSize = null)
    {
        if (await db.FindProjectIdAsync(slug, cancellationToken) is not { } projectId)
        {
            return Problems.NotFound("Project not found.");
        }

        var errors = new Dictionary<string, string[]>();
        var paging = Paging.Read(page, pageSize, errors);
        var filter = new FindingFilter(
            ReadEnums<FindingStatus>("status", status, errors),
            ReadEnums<TriageState>("triage", triage, errors),
            ReadEnums<Level>("level", level, errors),
            QueryText.Read("tool", tool, MaxToolChars, errors),
            QueryText.Read("q", q, MaxSearchChars, errors));
        if (errors.Count > 0)
        {
            return Problems.Validation(errors);
        }

        return TypedResults.Ok(await queries.ListAsync(projectId, filter, paging, cancellationToken));
    }

    private static async Task<IResult> GetAsync(Guid findingId, FindingQueries queries, CancellationToken cancellationToken) =>
        await queries.GetAsync(findingId, cancellationToken) is { } detail
            ? TypedResults.Ok(detail)
            : Problems.NotFound("Finding not found.");

    private static async Task<IResult> TriageAsync(
        Guid findingId,
        TriageUpdate body,
        ClaimsPrincipal user,
        TriageService triage,
        FindingQueries queries,
        CancellationToken cancellationToken)
    {
        // AddValidation has already restricted State to the enum names and capped the note.
        var keyId = Guid.Parse(user.FindFirstValue(ApiKeyAuthenticationHandler.KeyUidClaim)!);
        return await triage.UpdateAsync(findingId, Enum.Parse<TriageState>(body.State!, ignoreCase: true), body.Note, keyId, cancellationToken)
            ? await GetAsync(findingId, queries, cancellationToken)
            : Problems.NotFound("Finding not found.");
    }

    // Matching by name only: Enum.TryParse would also accept numbers and comma-separated lists.
    private static List<T> ReadEnums<T>(string field, string[]? values, Dictionary<string, string[]> errors)
        where T : struct, Enum
    {
        var names = Enum.GetNames<T>();
        var parsed = new List<T>();
        foreach (var value in values ?? [])
        {
            var name = names.FirstOrDefault(n => n.Equals(value, StringComparison.OrdinalIgnoreCase));
            if (name is null)
            {
                errors[field] = [$"Allowed values: {string.Join(", ", names)}."];
            }
            else
            {
                parsed.Add(Enum.Parse<T>(name));
            }
        }

        return parsed;
    }
}
