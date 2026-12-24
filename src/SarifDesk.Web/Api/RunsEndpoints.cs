using System.Diagnostics.Metrics;
using System.Globalization;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;
using Microsoft.OpenApi;
using SarifDesk.Core.Sarif;
using SarifDesk.Core.Text;
using SarifDesk.Data;
using SarifDesk.Web.Application;
using SarifDesk.Web.Auth;
using SarifDesk.Web.Observability;

namespace SarifDesk.Web.Api;

/// <summary>
/// SARIF upload and run routes.
/// </summary>
public static partial class RunsEndpoints
{
    private const int DefaultMaxUploadBytes = 10 * 1024 * 1024;
    private const int MaxBranchChars = 255;
    private const int MaxToolChars = 255;
    private const int DefaultTrendLimit = 30;
    private const int MaxTrendLimit = 100;

    private static readonly Counter<long> Rejected = Telemetry.Meter.CreateCounter<long>("sarifdesk.ingest.rejected");

    /// <summary>Maps the run routes.</summary>
    public static void MapRuns(this IEndpointRouteBuilder api)
    {
        api.MapPost("/projects/{slug}/runs", UploadAsync)
            .RequireAuthorization(ScopePolicies.Ingest)
            .RequireRateLimiting(RateLimiting.Ingest)
            .Produces<IngestResult>(StatusCodes.Status201Created)
            .Produces<IngestResult>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge)
            .ProducesProblem(StatusCodes.Status415UnsupportedMediaType)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .AddOpenApiOperationTransformer((operation, _, _) =>
            {
                // The body is read by hand for the size cap, so the generator cannot see it.
                operation.RequestBody = new OpenApiRequestBody
                {
                    Required = true,
                    Content = new Dictionary<string, OpenApiMediaType>
                    {
                        ["application/sarif+json"] = new(),
                        ["application/json"] = new(),
                    },
                };
                return Task.CompletedTask;
            });
        api.MapGet("/projects/{slug}/runs", ListAsync)
            .RequireAuthorization(ScopePolicies.Read)
            .Produces<Page<RunDto>>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);
        api.MapGet("/projects/{slug}/trend", TrendAsync)
            .RequireAuthorization(ScopePolicies.Read)
            .Produces<IReadOnlyList<TrendPoint>>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);
        api.MapGet("/runs/{runId:guid}", GetAsync)
            .RequireAuthorization(ScopePolicies.Read)
            .Produces<RunDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);
        api.MapGet("/runs/{baseRunId:guid}/diff/{headRunId:guid}", DiffAsync)
            .RequireAuthorization(ScopePolicies.Read)
            .Produces<RunDiff>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
    }

    private static async Task<IResult> ListAsync(
        string slug,
        SarifDeskDbContext db,
        CancellationToken cancellationToken,
        string? tool = null,
        string? page = null,
        string? pageSize = null)
    {
        if (await db.FindProjectIdAsync(slug, cancellationToken) is not { } projectId)
        {
            return Problems.NotFound("Project not found.");
        }

        var errors = new Dictionary<string, string[]>();
        var paging = Paging.Read(page, pageSize, errors);
        var toolName = QueryText.Read("tool", tool, MaxToolChars, errors);
        if (errors.Count > 0)
        {
            return Problems.Validation(errors);
        }

        var query = db.Runs.AsNoTracking().Where(r => r.ProjectId == projectId && (toolName == null || r.ToolName == toolName));
        var total = await query.CountAsync(cancellationToken);
        var runs = await query
            .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.RunIndex).ThenByDescending(r => r.Id)
            .Skip(paging.Skip).Take(paging.Size)
            .ToListAsync(cancellationToken);
        return TypedResults.Ok(new Page<RunDto>(
            runs.Select(r => RunDto.From(r, slug)).ToList(), paging.Number, paging.Size, total));
    }

    private static async Task<IResult> TrendAsync(
        string slug,
        SarifDeskDbContext db,
        CancellationToken cancellationToken,
        string? tool = null,
        string? limit = null)
    {
        if (await db.FindProjectIdAsync(slug, cancellationToken) is not { } projectId)
        {
            return Problems.NotFound("Project not found.");
        }

        var errors = new Dictionary<string, string[]>();
        var take = Paging.ReadInt("limit", limit, DefaultTrendLimit, MaxTrendLimit, errors);
        var toolName = QueryText.Read("tool", tool, MaxToolChars, errors);
        if (errors.Count > 0)
        {
            return Problems.Validation(errors);
        }

        // The newest N runs, returned oldest first so a chart can draw them left to right.
        var runs = await db.Runs.AsNoTracking()
            .Where(r => r.ProjectId == projectId && (toolName == null || r.ToolName == toolName))
            .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.RunIndex).ThenByDescending(r => r.Id)
            .Take(take)
            .ToListAsync(cancellationToken);
        runs.Reverse();
        return TypedResults.Ok(runs
            .Select(r => new TrendPoint(
                r.Id, r.CreatedAt.UtcDateTime, r.ToolName, r.TotalCount, r.NewCount, r.FixedCount, r.RegressedCount))
            .ToList());
    }

    private static async Task<IResult> GetAsync(Guid runId, SarifDeskDbContext db, CancellationToken cancellationToken)
    {
        var run = await db.Runs.AsNoTracking().Include(r => r.Project)
            .SingleOrDefaultAsync(r => r.Id == runId, cancellationToken);
        return run is null ? Problems.NotFound("Run not found.") : TypedResults.Ok(RunDto.From(run, run.Project!.Slug));
    }

    private static async Task<IResult> DiffAsync(
        Guid baseRunId,
        Guid headRunId,
        DiffService diffs,
        CancellationToken cancellationToken,
        string? page = null,
        string? pageSize = null)
    {
        var errors = new Dictionary<string, string[]>();
        var paging = Paging.Read(page, pageSize, errors);
        if (errors.Count > 0)
        {
            return Problems.Validation(errors);
        }

        var outcome = await diffs.CompareAsync(baseRunId, headRunId, paging, cancellationToken);
        if (outcome.NotComparable)
        {
            return Problems.Create(StatusCodes.Status422UnprocessableEntity, "runs-not-comparable", "Runs not comparable",
                "Both runs must belong to the same project and tool.");
        }

        return outcome.Diff is null ? Problems.NotFound("Run not found.") : TypedResults.Ok(outcome.Diff);
    }

    private static async Task<IResult> UploadAsync(
        string slug,
        HttpContext context,
        SarifDeskDbContext db,
        IngestService ingest,
        IConfiguration configuration,
        CancellationToken cancellationToken,
        string? commit = null,
        string? branch = null)
    {
        var projectId = await db.FindProjectIdAsync(slug, cancellationToken);
        if (projectId is null)
        {
            return Problems.NotFound("Project not found.");
        }

        if (!IsSarifContentType(context.Request.ContentType))
        {
            return Reject(StatusCodes.Status415UnsupportedMediaType, "unsupported-media-type", "Unsupported Media Type",
                "Send application/json or application/sarif+json.");
        }

        var errors = new Dictionary<string, string[]>();
        if (commit is not null && !CommitPattern().IsMatch(commit))
        {
            errors["commit"] = ["Must be 7 to 64 hexadecimal characters."];
        }

        if (branch is not null && !IsValidBranch(branch))
        {
            errors["branch"] = [$"Must be at most {MaxBranchChars} characters without control characters."];
        }

        if (errors.Count > 0)
        {
            return Problems.Validation(errors);
        }

        var maxBytes = int.TryParse(
            configuration["SarifDesk:MaxUploadBytes"], NumberStyles.None, CultureInfo.InvariantCulture, out var configured)
            && configured > 0 ? configured : DefaultMaxUploadBytes;
        using var body = await RequestBody.ReadAsync(context, maxBytes, cancellationToken);
        if (body is null)
        {
            return Reject(StatusCodes.Status413PayloadTooLarge, "payload-too-large", "Payload Too Large",
                "The upload exceeds the size limit.");
        }

        var keyId = Guid.Parse(context.User.FindFirstValue(ApiKeyAuthenticationHandler.KeyUidClaim)!);
        IngestOutcome outcome;
        try
        {
            outcome = await ingest.IngestAsync(
                new IngestRequest(projectId.Value, body.Bytes, commit, branch, keyId), cancellationToken);
        }
        catch (SarifParseException ex)
        {
            var status = ex.Code == "malformed-sarif"
                ? StatusCodes.Status400BadRequest
                : StatusCodes.Status422UnprocessableEntity;
            return Reject(status, ex.Code, "SARIF rejected", ex.Message);
        }

        var result = new IngestResult(outcome.Duplicate, outcome.Runs.Select(run => RunDto.From(run, slug)).ToList());
        return outcome.Duplicate
            ? TypedResults.Ok(result)
            : TypedResults.Json(result, statusCode: StatusCodes.Status201Created);
    }

    private static IResult Reject(int status, string code, string title, string detail)
    {
        Rejected.Add(1, new KeyValuePair<string, object?>("reason", code));
        return Problems.Create(status, code, title, detail);
    }

    private static bool IsSarifContentType(string? contentType) =>
        MediaTypeHeaderValue.TryParse(contentType, out var parsed)
        && (parsed.MediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase)
            || parsed.MediaType.Equals("application/sarif+json", StringComparison.OrdinalIgnoreCase));

    private static bool IsValidBranch(string branch) =>
        branch.Length is > 0 and <= MaxBranchChars
        && !branch.Any(char.IsControl)
        && Sanitizer.Clean(branch, MaxBranchChars) == branch;

    [GeneratedRegex(@"\A[0-9a-fA-F]{7,64}\z")]
    private static partial Regex CommitPattern();
}
