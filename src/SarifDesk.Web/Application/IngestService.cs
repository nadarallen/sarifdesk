using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using SarifDesk.Core.Findings;
using SarifDesk.Core.Sarif;
using SarifDesk.Core.Text;
using SarifDesk.Data;
using SarifDesk.Data.Entities;
using SarifDesk.Web.Observability;

namespace SarifDesk.Web.Application;

/// <summary>Who is uploading what, and where it goes.</summary>
public sealed record IngestRequest(Guid ProjectId, ReadOnlyMemory<byte> Body, string? Commit, string? Branch, Guid KeyId);

/// <summary>The stored runs, one per tool; <see cref="Duplicate"/> means they already existed (FR-011).</summary>
public sealed record IngestOutcome(bool Duplicate, IReadOnlyList<Run> Runs);

/// <summary>
/// Stores one uploaded SARIF log: parse, sanitise, fingerprint and apply the lifecycle rules (ARCHITECTURE §5).
/// </summary>
public sealed class IngestService(SarifDeskDbContext db, TimeProvider time)
{
    private const int MaxIdChars = 255;
    private const int MaxTitleChars = 500;
    private const int MaxMessageChars = 4000;
    private const int MaxUriChars = 2048;

    private static readonly Counter<long> ResultCounter = Telemetry.Meter.CreateCounter<long>("sarifdesk.ingest.results");
    private static readonly Histogram<double> Duration = Telemetry.Meter.CreateHistogram<double>("sarifdesk.ingest.duration", "s");

    /// <summary>
    /// Stores every run of the log in one transaction, so an upload is all or nothing.
    /// </summary>
    /// <exception cref="SarifParseException">The body is not an acceptable SARIF log.</exception>
    public async Task<IngestOutcome> IngestAsync(IngestRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var started = Stopwatch.GetTimestamp();
        var hash = Convert.ToHexStringLower(SHA256.HashData(request.Body.Span));

        var parsed = Parse(request.Body);

        using var activity = Telemetry.ActivitySource.StartActivity("sarif.ingest");
        activity?.SetTag("sarifdesk.results", parsed.Sum(run => run.Results.Count));
        activity?.SetTag("sarifdesk.tool", string.Join(',', parsed.Select(run => run.ToolName).Distinct()));

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // One lock per (project, tool), always taken in the same order so two uploads cannot deadlock.
        foreach (var tool in parsed.Select(run => run.ToolName).Distinct().Order(StringComparer.Ordinal))
        {
            var lockName = $"{request.ProjectId}:{tool}";
            await db.Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({lockName}, 0))", cancellationToken);
        }

        // Read under the lock, so a concurrent identical upload is seen once it has committed.
        var latest = await LoadLatestRunsAsync(request.ProjectId, parsed, cancellationToken);
        if (latest.Count == parsed.Count && latest.All(run => run.ContentSha256 == hash))
        {
            return new IngestOutcome(true, latest.OrderBy(run => run.RunIndex).ToList());
        }

        // Read the clock under the lock so run order matches the order the lifecycle was applied in,
        // and keep it strictly increasing per tool: "latest upload" must never be a tie.
        // PostgreSQL keeps microseconds; truncating makes the response match later reads.
        var now = time.GetUtcNow();
        now = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
        foreach (var run in latest.Where(run => run.CreatedAt >= now))
        {
            now = run.CreatedAt.AddTicks(TimeSpan.TicksPerMicrosecond);
        }

        var runs = new List<Run>(parsed.Count);
        var outcomes = new List<LifecycleResult>(parsed.Count);
        foreach (var source in parsed)
        {
            var run = new Run
            {
                Id = Guid.CreateVersion7(now),
                ProjectId = request.ProjectId,
                RunIndex = source.RunIndex,
                ToolName = source.ToolName,
                ToolVersion = source.ToolVersion,
                ToolUri = source.ToolUri,
                CommitSha = request.Commit,
                Branch = request.Branch,
                ExecutionSuccessful = source.ExecutionSuccessful,
                ContentSha256 = hash,
                SkippedCount = source.SkippedCount,
                DuplicateCount = source.DuplicateCount,
                CreatedAt = now,
                UploadedByKeyId = request.KeyId,
            };
            outcomes.Add(await ApplyAsync(run, source.Results, cancellationToken));
            runs.Add(run);
        }

        await transaction.CommitAsync(cancellationToken);
        RecordMetrics(outcomes, Stopwatch.GetElapsedTime(started));
        return new IngestOutcome(false, runs);
    }

    // The newest run of each uploaded tool; tools never seen before are simply missing.
    private async Task<List<Run>> LoadLatestRunsAsync(
        Guid projectId, List<CleanRun> uploaded, CancellationToken cancellationToken)
    {
        var latest = new List<Run>(uploaded.Count);
        foreach (var tool in uploaded.Select(run => run.ToolName))
        {
            var run = await db.Runs.AsNoTracking()
                .Where(r => r.ProjectId == projectId && r.ToolName == tool)
                .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
                .FirstOrDefaultAsync(cancellationToken);
            if (run is not null)
            {
                latest.Add(run);
            }
        }

        return latest;
    }

    private async Task<LifecycleResult> ApplyAsync(Run run, IReadOnlyList<CleanResult> results, CancellationToken cancellationToken)
    {
        var findings = await db.Findings
            .Where(f => f.ProjectId == run.ProjectId && f.ToolName == run.ToolName)
            .ToDictionaryAsync(f => f.Fingerprint, StringComparer.Ordinal, cancellationToken);
        var current = results.Select(r => r.Fingerprint).ToHashSet(StringComparer.Ordinal);
        var lifecycle = Lifecycle.Apply(
            findings.ToDictionary(f => f.Key, f => f.Value.Status, StringComparer.Ordinal),
            current,
            closeAbsent: run.ExecutionSuccessful != false);

        run.TotalCount = current.Count;
        run.NewCount = lifecycle.NewCount;
        run.FixedCount = lifecycle.FixedCount;
        run.RegressedCount = lifecycle.RegressedCount;
        db.Runs.Add(run);

        foreach (var (fingerprint, finding) in findings)
        {
            var status = lifecycle.Statuses[fingerprint];
            if (status == FindingStatus.Fixed && finding.Status != FindingStatus.Fixed)
            {
                finding.FixedInRunId = run.Id;
            }

            finding.Status = status;
        }

        foreach (var result in results)
        {
            if (!findings.TryGetValue(result.Fingerprint, out var finding))
            {
                finding = new Finding
                {
                    Id = Guid.CreateVersion7(run.CreatedAt),
                    ProjectId = run.ProjectId,
                    ToolName = run.ToolName,
                    Fingerprint = result.Fingerprint,
                    RuleId = result.RuleId,
                    Title = result.Title,
                    LatestMessage = result.Message,
                    Status = lifecycle.Statuses[result.Fingerprint],
                    FirstSeenRunId = run.Id,
                    FirstSeenAt = run.CreatedAt,
                };
                db.Findings.Add(finding);
            }

            finding.RuleId = result.RuleId;
            finding.Title = result.Title;
            finding.HelpUri = result.HelpUri;
            finding.SecuritySeverity = result.SecuritySeverity;
            finding.Tags = result.Tags;
            finding.Level = result.Level;
            finding.LatestMessage = result.Message;
            finding.LocationUri = result.LocationUri;
            finding.StartLine = result.StartLine;
            finding.LastSeenRunId = run.Id;
            finding.LastSeenAt = run.CreatedAt;
            finding.FixedInRunId = null;

            db.Occurrences.Add(new Occurrence
            {
                RunId = run.Id,
                FindingId = finding.Id,
                Level = result.Level,
                Message = result.Message,
                LocationUri = result.LocationUri,
                StartLine = result.StartLine,
                StartColumn = result.StartColumn,
            });
        }

        await db.SaveChangesAsync(cancellationToken);

        // A later run for the same tool must reload what this one just wrote.
        db.ChangeTracker.Clear();
        return lifecycle;
    }

    private static List<CleanRun> Parse(ReadOnlyMemory<byte> body)
    {
        using var activity = Telemetry.ActivitySource.StartActivity("sarif.parse");
        var log = SarifReader.Read(body, new SarifLimits());
        if (log.Runs.Count == 0)
        {
            throw new SarifParseException("malformed-sarif", "SARIF log contains no runs.");
        }

        return MergeByTool(log.Runs.Select(Clean).ToList());
    }

    // One log can hold several runs of one tool (CodeQL writes one per language). Applied one after the
    // other, each would mark the others' findings Fixed, so they become a single result set.
    private static List<CleanRun> MergeByTool(List<CleanRun> runs) => runs
        .GroupBy(run => run.ToolName, StringComparer.Ordinal)
        .Select(group =>
        {
            var parts = group.ToList();
            var results = parts.SelectMany(p => p.Results).DistinctBy(r => r.Fingerprint, StringComparer.Ordinal).ToList();
            bool? successful = parts.Any(p => p.ExecutionSuccessful == false) ? false
                : parts.All(p => p.ExecutionSuccessful == true) ? true
                : null;
            return parts[0] with
            {
                ExecutionSuccessful = successful,
                SkippedCount = parts.Sum(p => p.SkippedCount),
                DuplicateCount = parts.Sum(p => p.DuplicateCount) + parts.Sum(p => p.Results.Count) - results.Count,
                Results = results,
            };
        })
        .ToList();

    // Every string that reaches the database passes through here (SEC-004, ARCHITECTURE §5.2).
    // Sanitising costs as much as the input is long, so a value shared by many results (the tool name,
    // anything belonging to a rule) is cleaned once, never once per result: otherwise a small upload with
    // one huge string and thousands of results would take hours.
    private static CleanRun Clean(SarifRun run, int runIndex)
    {
        var toolName = Sanitizer.Clean(run.ToolName, MaxIdChars);
        var rules = new Dictionary<string, SarifRule>(StringComparer.Ordinal);
        foreach (var rule in run.Rules)
        {
            rules.TryAdd(rule.Id, rule);
        }

        // Keyed by reference: results resolved through ruleIndex share the rule's ID string.
        var ids = new Dictionary<string, (string Id, CleanRule? Rule)>(ReferenceEqualityComparer.Instance);
        var cleanedRules = new Dictionary<SarifRule, CleanRule>(ReferenceEqualityComparer.Instance);

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var results = new List<CleanResult>(run.Results.Count);
        var duplicates = 0;
        foreach (var result in run.Results)
        {
            if (!ids.TryGetValue(result.RuleId, out var entry))
            {
                var id = Sanitizer.Clean(result.RuleId, MaxIdChars);
                CleanRule? cleaned = null;
                if (rules.TryGetValue(result.RuleId, out var source) && !cleanedRules.TryGetValue(source, out cleaned))
                {
                    cleaned = Clean(source);
                    cleanedRules.Add(source, cleaned);
                }

                entry = (id, cleaned);
                ids.Add(result.RuleId, entry);
            }

            // Cleaning is idempotent, so hashing the cleaned names gives the same fingerprint as the raw ones.
            var fingerprint = Fingerprinter.Compute(toolName, entry.Id, result);
            if (!seen.Add(fingerprint))
            {
                duplicates++;
                continue;
            }

            results.Add(new CleanResult(
                fingerprint,
                entry.Id,
                entry.Rule?.Title ?? entry.Id,
                entry.Rule?.HelpUri,
                entry.Rule?.SecuritySeverity,
                entry.Rule is null ? [] : [.. entry.Rule.Tags],
                Enum.Parse<Level>(result.Level, ignoreCase: true),
                Sanitizer.Clean(result.Message, MaxMessageChars),
                Sanitizer.CleanOrNull(result.Location?.Uri, MaxUriChars),
                Positive(result.Location?.StartLine),
                Positive(result.Location?.StartColumn)));
        }

        return new CleanRun(
            runIndex,
            toolName,
            Sanitizer.CleanOrNull(run.ToolVersion, MaxIdChars),
            Sanitizer.CleanOrNull(run.ToolUri, MaxUriChars),
            run.ExecutionSuccessful,
            run.SkippedCount,
            duplicates,
            results);
    }

    private static CleanRule Clean(SarifRule rule) => new(
        FirstVisible(MaxTitleChars, rule.ShortDescription, rule.Name),
        Sanitizer.CleanOrNull(rule.HelpUri, MaxUriChars),
        rule.SecuritySeverity,
        rule.Tags.Select(tag => Sanitizer.Clean(tag, MaxIdChars)).Where(tag => tag.Length > 0).ToList());

    private static string? FirstVisible(int maxChars, params string?[] candidates) =>
        candidates.Select(c => Sanitizer.Clean(c, maxChars)).FirstOrDefault(c => !string.IsNullOrWhiteSpace(c));

    private static int? Positive(int? value) => value > 0 ? value : null;

    private static void RecordMetrics(List<LifecycleResult> outcomes, TimeSpan elapsed)
    {
        Duration.Record(elapsed.TotalSeconds);
        Add("new", outcomes.Sum(o => o.NewCount));
        Add("fixed", outcomes.Sum(o => o.FixedCount));
        Add("regressed", outcomes.Sum(o => o.RegressedCount));
        Add("unchanged", outcomes.Sum(o => o.UnchangedCount));

        static void Add(string outcome, int count) => ResultCounter.Add(count, new KeyValuePair<string, object?>("outcome", outcome));
    }

    private sealed record CleanRule(string? Title, string? HelpUri, decimal? SecuritySeverity, List<string> Tags);

    private sealed record CleanRun(
        int RunIndex,
        string ToolName,
        string? ToolVersion,
        string? ToolUri,
        bool? ExecutionSuccessful,
        int SkippedCount,
        int DuplicateCount,
        List<CleanResult> Results);

    private sealed record CleanResult(
        string Fingerprint,
        string RuleId,
        string Title,
        string? HelpUri,
        decimal? SecuritySeverity,
        List<string> Tags,
        Level Level,
        string Message,
        string? LocationUri,
        int? StartLine,
        int? StartColumn);
}
