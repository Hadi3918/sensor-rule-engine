using SensorRules.Domain.Entities;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Aggregation;

/// <summary>A value at a point in event time.</summary>
public readonly record struct TimedValue(DateTimeOffset Timestamp, double Value);

/// <summary>Statistics of one bucket. An empty bucket has <c>Count = 0</c> and no avg/min/max (not zero).</summary>
public sealed record BucketAggregate(DateTimeOffset BucketStart, int Count, double? Avg, double? Min, double? Max);

/// <summary>Bucketed count/avg/min/max. Which values are fed in (e.g. acceptable readings only) is the caller's decision.</summary>
public static class BucketAggregator
{
    /// <summary>
    /// Returns exactly <see cref="AggregationWindow.BucketCount"/> buckets in time order, empty ones included,
    /// so the result has the same shape whatever the data. Values outside the window are ignored and the
    /// input order does not matter.
    /// </summary>
    public static IReadOnlyList<BucketAggregate> Aggregate(IEnumerable<TimedValue> values, AggregationWindow window)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(window);

        var counts = new int[window.BucketCount];
        var sums = new double[window.BucketCount];
        var mins = new double[window.BucketCount];
        var maxes = new double[window.BucketCount];

        foreach (var (timestamp, value) in values)
        {
            if (window.BucketOf(timestamp) is not { } k)
            {
                continue;
            }

            if (counts[k] == 0)
            {
                mins[k] = value;
                maxes[k] = value;
            }
            else
            {
                mins[k] = Math.Min(mins[k], value);
                maxes[k] = Math.Max(maxes[k], value);
            }

            counts[k]++;
            sums[k] += value;
        }

        var buckets = new BucketAggregate[window.BucketCount];
        for (var k = 0; k < buckets.Length; k++)
        {
            buckets[k] = counts[k] == 0
                ? new BucketAggregate(window.BucketStart(k), 0, null, null, null)
                : new BucketAggregate(window.BucketStart(k), counts[k], sums[k] / counts[k], mins[k], maxes[k]);
        }

        return buckets;
    }
}