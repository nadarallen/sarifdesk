namespace SarifDesk.Web.Api;

/// <summary>
/// Caps the body of the small JSON routes, which would otherwise accept the server default of about 30 MB.
/// </summary>
public sealed class JsonBodyLimit
{
    /// <summary>Largest accepted body: 64 KiB.</summary>
    public const int MaxBytes = 64 * 1024;

    private JsonBodyLimit()
    {
    }

    /// <summary>Endpoint metadata that switches the cap on.</summary>
    public static JsonBodyLimit Metadata { get; } = new();

    /// <summary>
    /// Reads a marked endpoint's body up to the cap before model binding sees it, so chunked bodies are
    /// covered too.
    /// </summary>
    public static async Task EnforceAsync(HttpContext context, RequestDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        if (context.GetEndpoint()?.Metadata.GetMetadata<JsonBodyLimit>() is null)
        {
            await next(context);
            return;
        }

        using var body = await RequestBody.ReadAsync(context, MaxBytes, context.RequestAborted);
        if (body is null)
        {
            context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
            return;
        }

        var original = context.Request.Body;
        using var buffered = new MemoryStream(body.Bytes.ToArray(), writable: false);
        context.Request.Body = buffered;
        try
        {
            await next(context);
        }
        finally
        {
            context.Request.Body = original;
        }
    }
}
