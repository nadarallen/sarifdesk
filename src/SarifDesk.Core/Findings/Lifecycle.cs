namespace SarifDesk.Core.Findings;

/// <summary>
/// Outcome of applying lifecycle transition rules to existing findings and a new run's fingerprints.
/// </summary>
public sealed record LifecycleResult(
    IReadOnlyDictionary<string, FindingStatus> Statuses,
    int NewCount,
    int UnchangedCount,
    int FixedCount,
    int RegressedCount);

/// <summary>
/// Pure lifecycle state transition rules evaluated per project and tool on every run ingest (FR-005).
/// </summary>
public static class Lifecycle
{
    /// <summary>
    /// Computes the next <see cref="FindingStatus"/> for every known fingerprint and the transition counts.
    /// </summary>
    /// <param name="existing">Status of every known finding of this project and tool.</param>
    /// <param name="current">Fingerprints the new run reported.</param>
    /// <param name="closeAbsent">
    /// False for a run whose scanner failed: it may have reported only part of what it would find,
    /// so absence proves nothing and absent findings keep their status.
    /// </param>
    public static LifecycleResult Apply(
        IReadOnlyDictionary<string, FindingStatus> existing,
        IReadOnlySet<string> current,
        bool closeAbsent = true)
    {
        ArgumentNullException.ThrowIfNull(existing);
        ArgumentNullException.ThrowIfNull(current);

        var statuses = new Dictionary<string, FindingStatus>(existing.Count + current.Count, StringComparer.Ordinal);
        var newCount = 0;
        var unchangedCount = 0;
        var fixedCount = 0;
        var regressedCount = 0;

        foreach (var (fingerprint, previous) in existing)
        {
            var inCurrent = current.Contains(fingerprint);
            switch (previous)
            {
                case FindingStatus.New or FindingStatus.Open or FindingStatus.Regressed when inCurrent:
                    statuses[fingerprint] = FindingStatus.Open;
                    unchangedCount++;
                    break;
                case FindingStatus.New or FindingStatus.Open or FindingStatus.Regressed when !closeAbsent:
                    statuses[fingerprint] = previous;
                    break;
                case FindingStatus.New or FindingStatus.Open or FindingStatus.Regressed:
                    statuses[fingerprint] = FindingStatus.Fixed;
                    fixedCount++;
                    break;
                case FindingStatus.Fixed when inCurrent:
                    statuses[fingerprint] = FindingStatus.Regressed;
                    regressedCount++;
                    break;
                case FindingStatus.Fixed:
                    statuses[fingerprint] = FindingStatus.Fixed;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(existing), previous, "Unknown finding status.");
            }
        }

        foreach (var fingerprint in current)
        {
            if (!existing.ContainsKey(fingerprint))
            {
                statuses[fingerprint] = FindingStatus.New;
                newCount++;
            }
        }

        return new LifecycleResult(statuses, newCount, unchangedCount, fixedCount, regressedCount);
    }
}
