using SensorRules.Domain.Entities;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Ingestion;

public enum DuplicateKind
{
    /// <summary>First occurrence of the key.</summary>
    None,

    /// <summary>Same key and same value as an earlier occurrence: a harmless re-send.</summary>
    Identical,

    /// <summary>Same key but a different value: the input disagrees with itself.</summary>
    Conflicting,
}

/// <param name="Kind">Whether, and how, the reading duplicates an earlier one.</param>
/// <param name="Original">The earlier occurrence that is kept, when <paramref name="Kind"/> is not <see cref="DuplicateKind.None"/>.</param>
public sealed record DuplicateCheck(DuplicateKind Kind, SensorReading? Original)
{
    public bool IsDuplicate => DetermineIsDuplicate();

    private bool DetermineIsDuplicate()
    {
        return Kind != DuplicateKind.None;
    }
}

/// <summary>
/// Removes duplicates by the <c>(deviceId, metric, ts, seq)</c> key with a <b>first-wins</b> policy:
/// the first occurrence in input order is kept, later ones are dropped and reported.
/// </summary>
/// <remarks>
/// First-wins (rather than last-wins) is deterministic for a given file and matches what persistence
/// does across runs (insert-if-absent): re-processing never silently replaces a stored value and
/// therefore never changes earlier classifications or alerts. Conflicting duplicates are surfaced
/// separately so that data-quality problems remain visible.
/// </remarks>
public sealed class Deduplicator
{
    private readonly Dictionary<ReadingKey, SensorReading> _seen = [];

    public int UniqueCount => GetUniqueCount();

    private int GetUniqueCount()
    {
        return _seen.Count;
    }

    /// <summary>Registers <paramref name="reading"/> if its key is new; otherwise reports the kept original.</summary>
    public DuplicateCheck Register(SensorReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);

        if (_seen.TryAdd(reading.Key, reading))
        {
            return new DuplicateCheck(DuplicateKind.None, null);
        }

        var original = _seen[reading.Key];
        var kind = original.Value.Equals(reading.Value) ? DuplicateKind.Identical : DuplicateKind.Conflicting;
        return new DuplicateCheck(kind, original);
    }
}