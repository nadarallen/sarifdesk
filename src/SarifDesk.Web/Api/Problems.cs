using System.Diagnostics;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;

namespace SarifDesk.Web.Api;

/// <summary>
/// Helpers and ProblemDetails customisation for RFC 9457 API error responses.
/// </summary>
public static class Problems
{
    /// <summary>
    /// Base URI prefix for all problem type identifiers.
    /// </summary>
    public const string TypePrefix = "https://sarifdesk.dev/problems/";

    private const int MaxDetailLength = 200;

    /// <summary>
    /// Ensures every ProblemDetails payload has a stable problem type URI and traceId.
    /// </summary>
    public static void Customize(ProblemDetailsContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var problem = context.ProblemDetails;
        var status = problem.Status ?? context.HttpContext.Response.StatusCode;
        problem.Status = status;

        if (string.IsNullOrEmpty(problem.Type) || !problem.Type.StartsWith(TypePrefix, StringComparison.Ordinal))
        {
            problem.Type = TypePrefix + DefaultCodeForStatus(status);
        }

        if (!string.IsNullOrEmpty(problem.Detail) && problem.Detail.Length > MaxDetailLength)
        {
            problem.Detail = problem.Detail[..MaxDetailLength];
        }

        // .NET's minimal-API validation keys errors by C# member name; the contract speaks camelCase.
        if (problem is HttpValidationProblemDetails validation)
        {
            validation.Errors = validation.Errors.ToDictionary(
                error => JsonNamingPolicy.CamelCase.ConvertName(error.Key), error => error.Value);
        }

        // A body that never reached validation (bad JSON) still gets the errors map the contract promises.
        if (problem is not HttpValidationProblemDetails && problem.Type == TypePrefix + "validation-failed")
        {
            problem.Extensions["errors"] = new Dictionary<string, string[]> { ["body"] = ["The body could not be read as JSON."] };
        }

        problem.Extensions["traceId"] = Activity.Current?.Id ?? context.HttpContext.TraceIdentifier;
    }

    /// <summary>
    /// Builds an <see cref="IResult"/> carrying RFC 9457 problem details with the documented type URI.
    /// </summary>
    public static IResult Create(int statusCode, string code, string title, string? detail = null)
    {
        var safeDetail = detail is { Length: > MaxDetailLength } ? detail[..MaxDetailLength] : detail;
        return TypedResults.Problem(
            detail: safeDetail,
            statusCode: statusCode,
            title: title,
            type: TypePrefix + code);
    }

    /// <summary>A <c>validation-failed</c> problem for one field.</summary>
    public static IResult Validation(string field, string message) =>
        Validation(new Dictionary<string, string[]> { [field] = [message] });

    /// <summary>A <c>validation-failed</c> problem with per-field messages.</summary>
    public static IResult Validation(IDictionary<string, string[]> errors) =>
        TypedResults.ValidationProblem(errors, title: "Validation failed", type: TypePrefix + "validation-failed");

    /// <summary>A <c>not-found</c> problem.</summary>
    public static IResult NotFound(string detail) =>
        Create(StatusCodes.Status404NotFound, "not-found", "Not Found", detail);

    private static string DefaultCodeForStatus(int statusCode) => statusCode switch
    {
        StatusCodes.Status400BadRequest => "validation-failed",
        StatusCodes.Status401Unauthorized => "unauthenticated",
        StatusCodes.Status403Forbidden => "forbidden",
        StatusCodes.Status404NotFound => "not-found",
        StatusCodes.Status409Conflict => "conflict",
        StatusCodes.Status413PayloadTooLarge => "payload-too-large",
        StatusCodes.Status415UnsupportedMediaType => "unsupported-media-type",
        StatusCodes.Status429TooManyRequests => "rate-limited",
        _ => "internal",
    };
}
