using System.Security.Cryptography;
using System.Text;
using SarifDesk.Core.Sarif;
using SarifDesk.Core.Text;

namespace SarifDesk.Core.Findings;

/// <summary>
/// Computes a stable, versioned SHA-256 fingerprint for a SARIF result so findings correlate across runs (FR-004).
/// </summary>
public static class Fingerprinter
{
    private const int MaxIdChars = 255;
    private const int MaxInputValueChars = 1024;
    private const int MaxMessageChars = 4000;

    /// <summary>
    /// Computes <c>v1:&lt;64 lowercase hex&gt;</c> using <c>fingerprints</c>, else <c>partialFingerprints</c>, else normalised location and message.
    /// </summary>
    public static string Compute(string toolName, string ruleId, SarifResult result)
    {
        ArgumentNullException.ThrowIfNull(toolName);
        ArgumentNullException.ThrowIfNull(ruleId);
        ArgumentNullException.ThrowIfNull(result);

        var cleanTool = Sanitizer.Clean(toolName, MaxIdChars);
        var cleanRule = Sanitizer.Clean(ruleId, MaxIdChars);
        var (source, value) = SelectInput(result);

        var preimage = $"{cleanTool}\n{cleanRule}\n{source}\n{value}";
        var bytes = Encoding.UTF8.GetBytes(preimage);
        var hash = SHA256.HashData(bytes);

        return $"v1:{Convert.ToHexStringLower(hash)}";
    }

    private static (string Source, string Value) SelectInput(SarifResult result)
    {
        if (TryFormatDictionary(result.Fingerprints, out var fpValue))
        {
            return ("fp", fpValue);
        }

        if (TryFormatDictionary(result.PartialFingerprints, out var pfpValue))
        {
            return ("pfp", pfpValue);
        }

        var normalizedUri = NormalizeUri(result.Location?.Uri);
        var collapsedMessage = CollapseWhitespace(Sanitizer.Clean(result.Message, MaxMessageChars));
        var cappedMessage = Sanitizer.Clean(collapsedMessage, MaxInputValueChars);

        return ("loc", $"{normalizedUri}\n{cappedMessage}");
    }

    private static bool TryFormatDictionary(IReadOnlyDictionary<string, string> entries, out string formatted)
    {
        if (entries.Count == 0)
        {
            formatted = string.Empty;
            return false;
        }

        var ordered = entries
            .Select(kvp => (Key: Sanitizer.Clean(kvp.Key, MaxInputValueChars), Value: Sanitizer.Clean(kvp.Value, MaxInputValueChars)))
            .Where(pair => !string.IsNullOrWhiteSpace(pair.Value)
                && !string.Equals(pair.Value, "requires login", StringComparison.Ordinal))
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .ThenBy(pair => pair.Value, StringComparer.Ordinal)
            .Select(pair => $"{pair.Key}={pair.Value}")
            .ToArray();

        if (ordered.Length == 0)
        {
            formatted = string.Empty;
            return false;
        }

        formatted = string.Join('\n', ordered);
        return true;
    }

    private static string NormalizeUri(string? uri)
    {
        if (string.IsNullOrEmpty(uri))
        {
            return string.Empty;
        }

        var normalized = uri.Replace('\\', '/');
        while (normalized.StartsWith("./", StringComparison.Ordinal))
        {
            normalized = normalized[2..];
        }

        return Sanitizer.Clean(normalized, MaxInputValueChars);
    }

    private static string CollapseWhitespace(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}
