using System.Globalization;

namespace SarifDesk.Web.Api;

/// <summary>
/// Validated <c>page</c> / <c>pageSize</c> query values (API_CONTRACTS §1).
/// </summary>
public readonly record struct Paging(int Number, int Size)
{
    private const int DefaultSize = 50;
    private const int MaxSize = 200;

    // Keeps (page - 1) * pageSize inside an int.
    private const int MaxNumber = int.MaxValue / MaxSize;

    /// <summary>Rows to skip.</summary>
    public int Skip => (Number - 1) * Size;

    /// <summary>Parses the query values, adding a message to <paramref name="errors"/> for each bad one.</summary>
    public static Paging Read(string? page, string? pageSize, Dictionary<string, string[]> errors) => new(
        ReadInt("page", page, 1, MaxNumber, errors),
        ReadInt("pageSize", pageSize, DefaultSize, MaxSize, errors));

    /// <summary>Parses an optional integer between 1 and <paramref name="max"/>.</summary>
    public static int ReadInt(string field, string? raw, int fallback, int max, Dictionary<string, string[]> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (raw is null)
        {
            return fallback;
        }

        if (int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value >= 1 && value <= max)
        {
            return value;
        }

        errors[field] = [$"Must be a whole number from 1 to {max}."];
        return fallback;
    }
}
