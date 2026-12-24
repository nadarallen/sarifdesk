namespace SarifDesk.Data.Entities;

/// <summary>
/// A scoped API credential. Only the SHA-256 of its secret is stored (SEC-007).
/// </summary>
public sealed class ApiKey
{
    /// <summary>Time-ordered identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Public 8-character lookup identifier; safe to log.</summary>
    public required string KeyId { get; set; }

    /// <summary>Operator-chosen label.</summary>
    public required string Name { get; set; }

    /// <summary>SHA-256 of the secret part.</summary>
    public required byte[] SecretSha256 { get; set; }

    /// <summary>Granted scope names (<c>ingest</c>, <c>read</c>, <c>triage</c>).</summary>
    public List<string> Scopes { get; set; } = [];

    /// <summary>Creation time (UTC).</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Last successful use, updated at most once a minute.</summary>
    public DateTimeOffset? LastUsedAt { get; set; }

    /// <summary>Set when the key is revoked.</summary>
    public DateTimeOffset? RevokedAt { get; set; }
}
