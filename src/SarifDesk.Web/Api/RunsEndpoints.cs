using System.Diagnostics.Metrics;
using System.Globalization;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;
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

    private static readonly Counter<long> Rejected = Telemetry.Meter.CreateCounter<long>("sarifdesk.ingest.rejected");

    /// <summary>Maps the run routes.</summary>
    public static void MapRuns(this IEndpointRouteBuilder api)
    {
        api.MapPost("/projects/{slug}/runs", UploadAsync)
            .RequireAuthorization(ScopePolicies.Ingest)
            .RequireRateLimiting(RateLimiting.Ingest)
            .Produces<IngestResult>(StatusCodes.Status201Created)
            .Produces<IngestResult>();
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
        var projectId = await db.Projects.Where(p => p.Slug == slug)
            .Select(p => (Guid?)p.Id).SingleOrDefaultAsync(cancellationToken);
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
