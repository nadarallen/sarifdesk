namespace SarifDesk.Core.Sarif;

/// <summary>
/// Raised when a SARIF payload violates syntax, schema subset, or safety limits.
/// <see cref="Code"/> maps directly to the API problem detail codes in API_CONTRACTS §2.
/// </summary>
public sealed class SarifParseException : Exception
{
    /// <summary>
    /// Creates a parse failure with a stable problem code and human-readable detail.
    /// </summary>
    public SarifParseException(string code, string detail)
        : base(detail)
    {
        Code = code;
    }

    /// <summary>
    /// Creates a parse failure wrapping an underlying exception.
    /// </summary>
    public SarifParseException(string code, string detail, Exception innerException)
        : base(detail, innerException)
    {
        Code = code;
    }

    /// <summary>Machine-readable problem code (for example <c>malformed-sarif</c>).</summary>
    public string Code { get; }
}
