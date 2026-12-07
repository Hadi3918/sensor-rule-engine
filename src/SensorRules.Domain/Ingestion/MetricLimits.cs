using SensorRules.Domain.Entities;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Ingestion;

/// <summary>Inclusive physical range of a metric.</summary>
public readonly record struct ValueRange
{
    public ValueRange(double min, double max)
    {
        if (double.IsNaN(min) || double.IsNaN(max) || min > max)
        {
            throw new ArgumentException($"Invalid range [{min}, {max}]: min must not exceed max.", nameof(min));
        }

        Min = min;
        Max = max;
    }

    public double Min { get; }

    public double Max { get; }

    public bool Contains(double value) => value >= Min && value <= Max;

    public override string ToString() => $"[{Min}, {Max}]";
}

/// <summary>
/// Physical plausibility limits per metric. A value outside them is <em>invalid data</em>
/// (a sensor fault or sentinel such as <c>-9999</c>), not a rule violation: rules judge
/// plausible values against business thresholds. Limits are configuration, not code.
/// </summary>
public sealed class MetricLimits
{
    private readonly Dictionary<string, ValueRange> _ranges;

    public MetricLimits(IReadOnlyDictionary<string, ValueRange> ranges)
    {
        ArgumentNullException.ThrowIfNull(ranges);
        _ranges = new Dictionary<string, ValueRange>(ranges, StringComparer.Ordinal);
    }

    /// <summary>No limits: every finite value is physically plausible.</summary>
    public static MetricLimits None { get; } = new(new Dictionary<string, ValueRange>());

    /// <summary>Returns the range for <paramref name="metric"/>; metrics without a configured range are not range-checked.</summary>
    public bool TryGetRange(string metric, out ValueRange range) => _ranges.TryGetValue(metric, out range);
}