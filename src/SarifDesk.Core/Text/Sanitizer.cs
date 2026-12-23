using System.Globalization;
using System.Text;

namespace SarifDesk.Core.Text;

/// <summary>
/// Strips dangerous control and bidi characters from untrusted SARIF text and truncates safely on text-element boundaries (SEC-004).
/// </summary>
public static class Sanitizer
{
    private const char Ellipsis = '\u2026';

    /// <summary>
    /// Returns a sanitised, length-bounded string (empty string if <paramref name="input"/> is null).
    /// </summary>
    public static string Clean(string? input, int maxChars)
    {
        if (maxChars < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxChars), "Maximum length must be non-negative.");
        }

        if (string.IsNullOrEmpty(input) || maxChars == 0)
        {
            return string.Empty;
        }

        var normalized = input.Replace("\r\n", "\n", StringComparison.Ordinal);
        var sb = new StringBuilder(normalized.Length);

        foreach (var ch in normalized)
        {
            if (!IsDisallowedControl(ch))
            {
                sb.Append(ch);
            }
        }

        var cleaned = sb.ToString();
        if (cleaned.Length <= maxChars)
        {
            return cleaned;
        }

        return TruncateAtTextElementBoundary(cleaned, maxChars);
    }

    /// <summary>
    /// Returns null when <paramref name="input"/> is null; otherwise applies <see cref="Clean"/>.
    /// </summary>
    public static string? CleanOrNull(string? input, int maxChars)
        => input is null ? null : Clean(input, maxChars);

    private static bool IsDisallowedControl(char ch)
    {
        if (ch is '\n' or '\t')
        {
            return false;
        }

        // C0 controls, DEL, and C1 controls.
        if (ch <= '\u001F' || ch == '\u007F' || (ch >= '\u0080' && ch <= '\u009F'))
        {
            return true;
        }

        // Unicode bidirectional formatting characters (Trojan Source).
        return ch is '\u061C' or '\u200E' or '\u200F'
            || (ch >= '\u202A' && ch <= '\u202E')
            || (ch >= '\u2066' && ch <= '\u2069');
    }

    private static string TruncateAtTextElementBoundary(string cleaned, int maxChars)
    {
        if (maxChars == 1)
        {
            return Ellipsis.ToString();
        }

        var budget = maxChars - 1;
        var sb = new StringBuilder(maxChars);
        var enumerator = StringInfo.GetTextElementEnumerator(cleaned);

        while (enumerator.MoveNext())
        {
            var element = enumerator.GetTextElement();
            if (sb.Length + element.Length > budget)
            {
                // An element larger than the whole budget can never fit, so keep as much of it as there
                // is room for; otherwise crafted values that differ only there would look identical.
                if (element.Length > budget)
                {
                    var take = budget - sb.Length;
                    if (take > 0 && char.IsHighSurrogate(element[take - 1]))
                    {
                        take--;
                    }

                    sb.Append(element, 0, take);
                }

                break;
            }

            sb.Append(element);
        }

        sb.Append(Ellipsis);
        return sb.ToString();
    }
}
