using SensorRules.Application.Ports;
using SensorRules.Domain.Aggregation;
using SensorRules.Domain.Readings;

namespace SensorRules.Application.Queries;

public sealed record AggregatesResult(SeriesKey Series, AggregationWindow Window, IReadOnlyList<BucketAggregate> Buckets);

/// <summary>
/// Bucketed statistics of a series over <c>[from, to)</c>, computed from <b>acceptable</b> readings only:
/// unacceptable readings are excluded by the query, so they can never leak into an average.
/// A series that has no stored readings gives the same shape: every bucket empty.
/// </summary>
public sealed class GetAggregatesHandler(IReadingQueries readings)
{
    public async Task<AggregatesResult> HandleAsync(SeriesKey series, AggregationWindow window, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(window);

        var values = await readings.GetAcceptableValuesAsync(series, window.From, window.To, cancellationToken).ConfigureAwait(false);
        return new AggregatesResult(series, window, BucketAggregator.Aggregate(values, window));
    }
}
