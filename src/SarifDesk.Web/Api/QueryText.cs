namespace SarifDesk.Web.Api;

/// <summary>Validates free-text query values before they reach the database.</summary>
public static class QueryText
{
    /// <summary>Returns the value, or null when it is absent, empty or rejected.</summary>
    public static string? Read(string field, string? value, int maxChars, Dictionary<string, string[]> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        // Tool names may contain newlines and tabs, but PostgreSQL cannot take NUL.
        if (value.Length <= maxChars && !value.Contains('\0', StringComparison.Ordinal))
        {
            return value;
        }

        errors[field] = [$"Must be at most {maxChars} characters and contain no NUL."];
        return null;
    }
}
