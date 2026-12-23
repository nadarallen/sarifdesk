using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using SarifDesk.Core.Text;

namespace SarifDesk.Core.Sarif;

/// <summary>
/// Reads untrusted SARIF 2.1.0 JSON into the supported subset model while enforcing structural and count caps.
/// </summary>
public static class SarifReader
{
    private const int MaxIdChars = 255;
    private const int MaxTagsPerRule = 10;
    private static ReadOnlySpan<byte> Utf8Bom => [0xEF, 0xBB, 0xBF];

    /// <summary>
    /// Parses UTF-8 SARIF JSON bytes into a <see cref="SarifLog"/>, throwing <see cref="SarifParseException"/> on any violation.
    /// </summary>
    public static SarifLog Read(ReadOnlyMemory<byte> utf8Json, SarifLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);

        if (utf8Json.Span.StartsWith(Utf8Bom))
        {
            utf8Json = utf8Json[Utf8Bom.Length..];
        }

        try
        {
            var options = new JsonDocumentOptions
            {
                MaxDepth = limits.MaxDepth,
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = false,
                AllowDuplicateProperties = false
            };
            using var doc = JsonDocument.Parse(utf8Json, options);

            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new SarifParseException("malformed-sarif", "SARIF root must be a JSON object.");
            }

            ValidateVersion(doc.RootElement);
            var runsElement = GetRequiredArray(doc.RootElement, "runs", "SARIF log must contain a 'runs' array.");

            if (runsElement.GetArrayLength() > limits.MaxRuns)
            {
                throw new SarifParseException("too-many-runs", $"SARIF log contains more than {limits.MaxRuns} runs.");
            }

            var runs = new List<SarifRun>(runsElement.GetArrayLength());
            var totalResults = 0;

            foreach (var runElement in runsElement.EnumerateArray())
            {
                if (runElement.ValueKind != JsonValueKind.Object)
                {
                    throw new SarifParseException("malformed-sarif", "Each entry in 'runs' must be a JSON object.");
                }

                runs.Add(ReadRun(runElement, limits, ref totalResults));
            }

            return new SarifLog(runs);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            throw new SarifParseException(
                "malformed-sarif",
                "Input is not valid JSON, contains malformed text, or exceeds the nesting depth limit.",
                ex);
        }
    }

    private static void ValidateVersion(JsonElement root)
    {
        if (!root.TryGetProperty("version", out var versionElement) || versionElement.ValueKind != JsonValueKind.String)
        {
            throw new SarifParseException("unsupported-sarif-version", "SARIF 'version' must be \"2.1.0\".");
        }

        if (!string.Equals(versionElement.GetString(), "2.1.0", StringComparison.Ordinal))
        {
            throw new SarifParseException("unsupported-sarif-version", "Only SARIF version \"2.1.0\" is supported.");
        }
    }

    private static SarifRun ReadRun(JsonElement runElement, SarifLimits limits, ref int totalResults)
    {
        var driver = GetDriverElement(runElement);
        var toolName = GetOptionalString(driver, "name");
        if (!HasNonEmptyId(toolName))
        {
            throw new SarifParseException("missing-tool-name", "Run is missing tool.driver.name.");
        }

        var toolVersion = GetOptionalString(driver, "version");
        var toolUri = GetOptionalString(driver, "informationUri");
        var executionSuccessful = ReadExecutionSuccessful(runElement);
        var rules = ReadRules(driver, limits);
        var rulesById = BuildRuleLookup(rules);

        var (results, skippedCount) = ReadResults(runElement, rules, rulesById, limits, ref totalResults);

        return new SarifRun(toolName, toolVersion, toolUri, executionSuccessful, rules, results, skippedCount);
    }

    private static JsonElement GetDriverElement(JsonElement runElement)
    {
        if (!runElement.TryGetProperty("tool", out var tool) || tool.ValueKind != JsonValueKind.Object
            || !tool.TryGetProperty("driver", out var driver) || driver.ValueKind != JsonValueKind.Object)
        {
            throw new SarifParseException("missing-tool-name", "Run is missing tool.driver.");
        }

        return driver;
    }

    private static bool? ReadExecutionSuccessful(JsonElement runElement)
    {
        if (!runElement.TryGetProperty("invocations", out var invocations) || invocations.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (invocations.ValueKind != JsonValueKind.Array)
        {
            throw new SarifParseException("malformed-sarif", "Run 'invocations' must be an array.");
        }

        foreach (var first in invocations.EnumerateArray())
        {
            if (first.ValueKind != JsonValueKind.Object)
            {
                throw new SarifParseException("malformed-sarif", "Invocation entry must be an object.");
            }

            if (first.TryGetProperty("executionSuccessful", out var exec) && exec.ValueKind != JsonValueKind.Null)
            {
                return exec.ValueKind switch
                {
                    JsonValueKind.True => true,
                    JsonValueKind.False => false,
                    _ => throw new SarifParseException("malformed-sarif", "'executionSuccessful' must be a boolean.")
                };
            }

            break;
        }

        return null;
    }

    private static List<SarifRule> ReadRules(JsonElement driver, SarifLimits limits)
    {
        if (!driver.TryGetProperty("rules", out var rulesElement) || rulesElement.ValueKind == JsonValueKind.Null)
        {
            return [];
        }

        if (rulesElement.ValueKind != JsonValueKind.Array)
        {
            throw new SarifParseException("malformed-sarif", "tool.driver.rules must be an array.");
        }

        if (rulesElement.GetArrayLength() > limits.MaxRulesPerRun)
        {
            throw new SarifParseException("too-many-rules", $"Run exceeds {limits.MaxRulesPerRun} rules.");
        }

        var rules = new List<SarifRule>(rulesElement.GetArrayLength());
        foreach (var ruleElement in rulesElement.EnumerateArray())
        {
            if (ruleElement.ValueKind != JsonValueKind.Object)
            {
                throw new SarifParseException("malformed-sarif", "Each rule must be a JSON object.");
            }

            var id = GetOptionalString(ruleElement, "id");
            if (!HasNonEmptyId(id))
            {
                throw new SarifParseException("malformed-sarif", "Rule is missing required 'id'.");
            }

            var name = GetOptionalString(ruleElement, "name");
            var shortDesc = GetMultiformatText(ruleElement, "shortDescription");
            var fullDesc = GetMultiformatText(ruleElement, "fullDescription");
            var helpUri = GetOptionalString(ruleElement, "helpUri");
            var defaultLevel = ReadDefaultRuleLevel(ruleElement);
            var (securitySeverity, tags) = ReadRuleProperties(ruleElement);

            rules.Add(new SarifRule(id, name, shortDesc, fullDesc, helpUri, defaultLevel, securitySeverity, tags));
        }

        return rules;
    }

    private static Dictionary<string, SarifRule> BuildRuleLookup(List<SarifRule> rules)
    {
        var map = new Dictionary<string, SarifRule>(rules.Count, StringComparer.Ordinal);
        foreach (var rule in rules)
        {
            map.TryAdd(rule.Id, rule);
        }

        return map;
    }

    private static (List<SarifResult> Results, int SkippedCount) ReadResults(
        JsonElement runElement,
        List<SarifRule> rules,
        Dictionary<string, SarifRule> rulesById,
        SarifLimits limits,
        ref int totalResults)
    {
        if (!runElement.TryGetProperty("results", out var resultsElement) || resultsElement.ValueKind == JsonValueKind.Null)
        {
            return ([], 0);
        }

        if (resultsElement.ValueKind != JsonValueKind.Array)
        {
            throw new SarifParseException("malformed-sarif", "Run 'results' must be an array.");
        }

        var count = resultsElement.GetArrayLength();
        totalResults += count;
        if (totalResults > limits.MaxResults)
        {
            throw new SarifParseException("too-many-results", $"SARIF log exceeds {limits.MaxResults} total results.");
        }

        var results = new List<SarifResult>(count);
        var skipped = 0;

        foreach (var resultElement in resultsElement.EnumerateArray())
        {
            if (resultElement.ValueKind != JsonValueKind.Object)
            {
                throw new SarifParseException("malformed-sarif", "Each result must be a JSON object.");
            }

            var kind = GetOptionalString(resultElement, "kind");
            if (kind is not null && !string.Equals(kind, "fail", StringComparison.Ordinal))
            {
                skipped++;
                continue;
            }

            var (ruleId, rule) = ResolveRule(resultElement, rules, rulesById);
            var level = NormalizeLevel(GetOptionalString(resultElement, "level"))
                ?? rule?.DefaultLevel
                ?? "warning";
            var message = GetMultiformatText(resultElement, "message") ?? string.Empty;
            var location = ReadFirstLocation(resultElement);
            var fingerprints = ReadStringDictionary(resultElement, "fingerprints");
            var partialFingerprints = ReadStringDictionary(resultElement, "partialFingerprints");

            results.Add(new SarifResult(ruleId, level, message, location, fingerprints, partialFingerprints));
        }

        return (results, skipped);
    }

    private static (string RuleId, SarifRule? Rule) ResolveRule(
        JsonElement resultElement,
        List<SarifRule> rules,
        Dictionary<string, SarifRule> rulesById)
    {
        var ruleId = GetOptionalString(resultElement, "ruleId");
        if (HasNonEmptyId(ruleId))
        {
            rulesById.TryGetValue(ruleId, out var matched);
            return (ruleId, matched);
        }

        if (resultElement.TryGetProperty("ruleIndex", out var indexElement) && indexElement.ValueKind != JsonValueKind.Null)
        {
            if (indexElement.ValueKind != JsonValueKind.Number || !indexElement.TryGetInt32(out var index))
            {
                throw new SarifParseException("malformed-sarif", "'ruleIndex' must be an integer.");
            }

            if (index >= 0 && index < rules.Count)
            {
                var rule = rules[index];
                return (rule.Id, rule);
            }
        }

        throw new SarifParseException("result-without-rule", "Result has neither a valid 'ruleId' nor a valid 'ruleIndex'.");
    }

    private static string? ReadDefaultRuleLevel(JsonElement ruleElement)
    {
        if (!ruleElement.TryGetProperty("defaultConfiguration", out var cfg) || cfg.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (cfg.ValueKind != JsonValueKind.Object)
        {
            throw new SarifParseException("malformed-sarif", "Rule 'defaultConfiguration' must be an object.");
        }

        return NormalizeLevel(GetOptionalString(cfg, "level"));
    }

    private static (decimal? SecuritySeverity, IReadOnlyList<string> Tags) ReadRuleProperties(JsonElement ruleElement)
    {
        if (!ruleElement.TryGetProperty("properties", out var props) || props.ValueKind == JsonValueKind.Null)
        {
            return (null, []);
        }

        if (props.ValueKind != JsonValueKind.Object)
        {
            throw new SarifParseException("malformed-sarif", "Rule 'properties' must be an object.");
        }

        decimal? severity = null;
        if (props.TryGetProperty("security-severity", out var sevElement) && sevElement.ValueKind != JsonValueKind.Null)
        {
            severity = ParseSecuritySeverity(sevElement);
        }

        var tags = Array.Empty<string>();
        if (props.TryGetProperty("tags", out var tagsElement) && tagsElement.ValueKind == JsonValueKind.Array)
        {
            var tagList = new List<string>(Math.Min(MaxTagsPerRule, tagsElement.GetArrayLength()));
            foreach (var tag in tagsElement.EnumerateArray())
            {
                if (tagList.Count >= MaxTagsPerRule)
                {
                    break;
                }

                if (tag.ValueKind == JsonValueKind.String)
                {
                    var text = tag.GetString();
                    if (!string.IsNullOrEmpty(text))
                    {
                        tagList.Add(text);
                    }
                }
            }

            tags = tagList.ToArray();
        }

        return (severity, tags);
    }

    private static decimal? ParseSecuritySeverity(JsonElement element)
    {
        decimal value;
        if (element.ValueKind == JsonValueKind.Number)
        {
            if (!element.TryGetDecimal(out value))
            {
                return null;
            }
        }
        else if (element.ValueKind == JsonValueKind.String)
        {
            if (!decimal.TryParse(element.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            {
                return null;
            }
        }
        else
        {
            return null;
        }

        return value is >= 0m and <= 10m ? value : null;
    }

    private static SarifLocation? ReadFirstLocation(JsonElement resultElement)
    {
        if (!resultElement.TryGetProperty("locations", out var locations) || locations.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (locations.ValueKind != JsonValueKind.Array)
        {
            throw new SarifParseException("malformed-sarif", "Result 'locations' must be an array.");
        }

        foreach (var first in locations.EnumerateArray())
        {
            if (first.ValueKind != JsonValueKind.Object)
            {
                throw new SarifParseException("malformed-sarif", "Location entry must be an object.");
            }

            string? uri = null;
            int? startLine = null;
            int? startColumn = null;

            if (first.TryGetProperty("physicalLocation", out var physical) && physical.ValueKind == JsonValueKind.Object)
            {
                if (physical.TryGetProperty("artifactLocation", out var artifact) && artifact.ValueKind == JsonValueKind.Object)
                {
                    uri = GetOptionalString(artifact, "uri");
                }

                if (physical.TryGetProperty("region", out var region) && region.ValueKind == JsonValueKind.Object)
                {
                    startLine = GetOptionalInt(region, "startLine");
                    startColumn = GetOptionalInt(region, "startColumn");
                }
            }

            if (string.IsNullOrEmpty(uri)
                && first.TryGetProperty("logicalLocations", out var logicals)
                && logicals.ValueKind == JsonValueKind.Array)
            {
                foreach (var logical in logicals.EnumerateArray())
                {
                    if (logical.ValueKind == JsonValueKind.Object)
                    {
                        uri = GetOptionalString(logical, "name");
                        if (!string.IsNullOrEmpty(uri))
                        {
                            break;
                        }
                    }
                }
            }

            return uri is null && startLine is null && startColumn is null
                ? null
                : new SarifLocation(uri, startLine, startColumn);
        }

        return null;
    }

    private static Dictionary<string, string> ReadStringDictionary(JsonElement parent, string propertyName)
    {
        if (!parent.TryGetProperty(propertyName, out var dictElement) || dictElement.ValueKind == JsonValueKind.Null)
        {
            return [];
        }

        if (dictElement.ValueKind != JsonValueKind.Object)
        {
            throw new SarifParseException("malformed-sarif", $"'{propertyName}' must be a JSON object.");
        }

        var dict = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var prop in dictElement.EnumerateObject())
        {
            if (prop.Value.ValueKind == JsonValueKind.String)
            {
                var val = prop.Value.GetString();
                if (val is not null)
                {
                    dict[prop.Name] = val;
                }
            }
        }

        return dict;
    }

    private static string? GetMultiformatText(JsonElement parent, string propertyName)
    {
        if (!parent.TryGetProperty(propertyName, out var element) || element.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new SarifParseException("malformed-sarif", $"'{propertyName}' must be a JSON object.");
        }

        // Only read .text; .markdown and .arguments/.id are deliberately discarded (SEC-003).
        return GetOptionalString(element, "text");
    }

    private static string? GetOptionalString(JsonElement parent, string propertyName)
    {
        if (!parent.TryGetProperty(propertyName, out var element) || element.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (element.ValueKind != JsonValueKind.String)
        {
            throw new SarifParseException("malformed-sarif", $"'{propertyName}' must be a string.");
        }

        return element.GetString();
    }

    private static int? GetOptionalInt(JsonElement parent, string propertyName)
    {
        if (!parent.TryGetProperty(propertyName, out var element) || element.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt32(out var value))
        {
            throw new SarifParseException("malformed-sarif", $"'{propertyName}' must be an integer.");
        }

        return value;
    }

    private static JsonElement GetRequiredArray(JsonElement parent, string propertyName, string errorDetail)
    {
        if (!parent.TryGetProperty(propertyName, out var element) || element.ValueKind != JsonValueKind.Array)
        {
            throw new SarifParseException("malformed-sarif", errorDetail);
        }

        return element;
    }

    private static bool HasNonEmptyId([NotNullWhen(true)] string? value)
        => !string.IsNullOrWhiteSpace(Sanitizer.Clean(value, MaxIdChars));

    private static string? NormalizeLevel(string? raw)
    {
        if (raw is null)
        {
            return null;
        }

        return raw.ToLowerInvariant() switch
        {
            "error" => "error",
            "warning" => "warning",
            "note" => "note",
            "none" => "none",
            _ => throw new SarifParseException("malformed-sarif", "Result or rule 'level' must be error, warning, note, or none.")
        };
    }
}
