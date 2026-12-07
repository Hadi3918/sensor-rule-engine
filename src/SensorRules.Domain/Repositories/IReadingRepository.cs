using SensorRules.Domain.Aggregation;
using SensorRules.Domain.Entities;
using SensorRules.Domain.Evaluation;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Repositories;

/// <summary>Persisted readings. The natural key <c>(deviceId, metric, ts, seq)</c> is unique in storage.</summary>
public interface IReadingRepository
{
    /// <summary>
    /// Inserts the readings whose key is not stored yet and returns exactly those. A key that is already
    /// stored keeps its stored value: first-wins holds across runs as well as within one.
    /// </summary>
    Task<IReadOnlyList<SensorReading>> AddNewAsync(IReadOnlyCollection<SensorReading> readings, Guid runId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SeriesKey>> GetSeriesKeysAsync(CancellationToken cancellationToken = default);

    /// <summary>Every stored reading of <paramref name="series"/>, in event-time order.</summary>
    Task<IReadOnlyList<SensorReading>> GetSeriesAsync(SeriesKey series, CancellationToken cancellationToken = default);

    /// <summary>Stores the classification of every reading of <paramref name="series"/>.</summary>
    Task SetStatusesAsync(SeriesKey series, IReadOnlyCollection<ClassifiedReading> classified, CancellationToken cancellationToken = default);

    Task<ReadingTotals> GetTotalsAsync(CancellationToken cancellationToken = default);

    /// <summary>Values of the acceptable readings of <paramref name="series"/> with <c>from &lt;= ts &lt; to</c>.</summary>
    Task<IReadOnlyList<TimedValue>> GetAcceptableValuesAsync(
        SeriesKey series, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default);

    /// <summary>Stored readings with their classification and violation reasons, ordered by device, metric and event time.</summary>
    Task<IReadOnlyList<StoredReading>> FindAsync(ReadingFilter filter, CancellationToken cancellationToken = default);
}