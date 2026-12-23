namespace SarifDesk.Core.Keys;

/// <summary>
/// Permission scopes granted to an API key (SEC-008).
/// </summary>
[Flags]
public enum KeyScope
{
    /// <summary>No permissions.</summary>
    None = 0,

    /// <summary>Allows uploading SARIF runs.</summary>
    Ingest = 1,

    /// <summary>Allows reading API resources and viewing the dashboard.</summary>
    Read = 2,

    /// <summary>Allows triaging findings and creating projects (implies <see cref="Read"/>).</summary>
    Triage = 4
}

/// <summary>
/// Parsing and capability helpers for <see cref="KeyScope"/>.
/// </summary>
public static class KeyScopeExtensions
{
    /// <summary>
    /// Parses a comma-separated scope list such as <c>"ingest,read"</c> into a <see cref="KeyScope"/> value.
    /// </summary>
    public static KeyScope Parse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            throw new ArgumentException("At least one scope must be provided.", nameof(raw));
        }

        var result = KeyScope.None;
        foreach (var part in raw.Split(',', StringSplitOptions.TrimEntries))
        {
            if (string.IsNullOrEmpty(part))
            {
                throw new ArgumentException("Scope list cannot contain empty entries.", nameof(raw));
            }

            result |= part.ToLowerInvariant() switch
            {
                "ingest" => KeyScope.Ingest,
                "read" => KeyScope.Read,
                "triage" => KeyScope.Triage,
                _ => throw new ArgumentException($"Unknown key scope '{part}'.", nameof(raw))
            };
        }

        return result;
    }

    /// <summary>
    /// Returns <c>true</c> when the scope includes <see cref="KeyScope.Read"/> or <see cref="KeyScope.Triage"/>.
    /// </summary>
    public static bool HasRead(this KeyScope scope)
        => (scope & (KeyScope.Read | KeyScope.Triage)) != 0;
}
