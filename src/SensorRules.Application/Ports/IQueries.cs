using SensorRules.Domain.Aggregation;
using SensorRules.Domain.Alerting;
using SensorRules.Domain.Evaluation;
using SensorRules.Domain.Readings;

namespace SensorRules.Application.Ports;

/// <summary>Read-only queries over stored readings, kept apart from the write-side <see cref="IReadingStore"/>.</summary>
public interface IReadingQueries
{
    /// <summary>Values of the acceptable readings of <paramref name="series"/> with <c>from &lt;= ts &lt; to</c>.</summary>
    Task<IReadOnlyList<TimedValue>> GetAcceptableValuesAsync(
        SeriesKey series, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default);

    /// <summary>Stored readings with their classification and violation reasons, ordered by device, metric and event time.</summary>
    Task<IReadOnlyList<StoredReading>> FindAsync(ReadingFilter filter, CancellationToken cancellationToken = default);
}

/// <param name="Limit">Most readings to return.</param>
public sealed record ReadingFilter(
    string? DeviceId = null,
    string? Metric = null,
    ReadingStatus? Status = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    int Limit = 100);

public sealed record StoredViolation(string RuleId, string Reason);

public sealed record StoredReading(SensorReading Reading, ReadingStatus? Status, IReadOnlyList<StoredViolation> Violations);

public interface IAlertQueries
{
    /// <summary>Alerts matching every given filter, ordered by start time.</summary>
    Task<IReadOnlyList<Alert>> FindAsync(AlertFilter filter, CancellationToken cancellationToken = default);
}

public sealed record AlertFilter(string? DeviceId = null, string? Metric = null, string? RuleId = null);
