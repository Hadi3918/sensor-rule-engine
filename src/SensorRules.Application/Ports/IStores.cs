using SensorRules.Domain.Alerting;
using SensorRules.Domain.Evaluation;
using SensorRules.Domain.Readings;

namespace SensorRules.Application.Ports;

/// <summary>Persisted readings. The natural key <c>(deviceId, metric, ts, seq)</c> is unique in storage.</summary>
public interface IReadingStore
{
    /// <summary>
    /// Inserts the readings whose key is not stored yet and returns exactly those. A key that is already
    /// stored keeps its stored value: first-wins holds across runs as well as within one.
    /// </summary>
    Task<IReadOnlyList<SensorReading>> AddNewAsync(IReadOnlyCollection<SensorReading> readings, Guid runId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SeriesKey>> GetSeriesKeysAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SensorReading>> GetSeriesAsync(SeriesKey series, CancellationToken cancellationToken = default);

    /// <summary>Stores the classification of every reading of <paramref name="series"/>.</summary>
    Task SetStatusesAsync(SeriesKey series, IReadOnlyCollection<ClassifiedReading> classified, CancellationToken cancellationToken = default);

    Task<ReadingTotals> GetTotalsAsync(CancellationToken cancellationToken = default);
}

/// <param name="Stored">All stored readings.</param>
/// <param name="Acceptable">Stored readings classified acceptable.</param>
/// <param name="Unacceptable">Stored readings classified unacceptable.</param>
public sealed record ReadingTotals(int Stored, int Acceptable, int Unacceptable);

/// <summary>Persisted rule results, one per (reading, applicable rule).</summary>
public interface IEvaluationStore
{
    /// <summary>Replaces every stored result of <paramref name="series"/> with <paramref name="evaluations"/>.</summary>
    Task ReplaceForSeriesAsync(SeriesKey series, IReadOnlyCollection<RuleEvaluation> evaluations, CancellationToken cancellationToken = default);

    Task<int> CountAsync(CancellationToken cancellationToken = default);
}

/// <summary>Persisted alerts, keyed by their deterministic <see cref="AlertId"/>.</summary>
public interface IAlertStore
{
    /// <summary>
    /// Makes the stored alerts of <paramref name="series"/> equal to <paramref name="alerts"/>: unknown ids are
    /// inserted, known ids updated in place, and alerts that no longer exist removed.
    /// </summary>
    Task<AlertChanges> ReplaceForSeriesAsync(SeriesKey series, IReadOnlyCollection<Alert> alerts, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Alert>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<int> CountAsync(CancellationToken cancellationToken = default);
}

/// <param name="Raised">Alerts that did not exist before.</param>
/// <param name="Updated">Existing alerts whose content changed (e.g. a late reading extended them).</param>
/// <param name="Unchanged">Existing alerts that stayed identical.</param>
/// <param name="Removed">Stored alerts that no longer follow from the data and rules.</param>
public sealed record AlertChanges(IReadOnlyList<Alert> Raised, IReadOnlyList<Alert> Updated, int Unchanged, int Removed)
{
    public static AlertChanges None { get; } = new([], [], 0, 0);

    public AlertChanges Combine(AlertChanges other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return new([.. Raised, .. other.Raised], [.. Updated, .. other.Updated], Unchanged + other.Unchanged, Removed + other.Removed);
    }
}

/// <summary>Audit record of one processing run.</summary>
/// <param name="RulesetFingerprint">Hash of the rules used; a different value on the next run triggers a full re-evaluation.</param>
public sealed record ProcessingRun(
    Guid RunId,
    DateTimeOffset StartedAt,
    DateTimeOffset CompletedAt,
    string Source,
    string RulesetFingerprint,
    int NewReadings,
    int AlertsRaised);

public interface IProcessingRunStore
{
    Task<ProcessingRun?> GetLastAsync(CancellationToken cancellationToken = default);

    Task AddAsync(ProcessingRun run, CancellationToken cancellationToken = default);
}

/// <summary>Runs work atomically: either everything a processing run writes is stored, or nothing is.</summary>
public interface IUnitOfWork
{
    Task ExecuteAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken = default);
}
