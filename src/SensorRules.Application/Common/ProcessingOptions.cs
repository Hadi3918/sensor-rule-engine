using SensorRules.Domain.Ingestion;

namespace SensorRules.Application.Common;

/// <summary>Settings that shape processing, bound from the <c>SensorRules</c> configuration section.</summary>
public sealed class ProcessingOptions
{
    public const string Section = "SensorRules";

    public AlertingOptions Alerting { get; set; } = new();

    public ValidationOptions Validation { get; set; } = new();
}

public sealed class AlertingOptions
{
    /// <summary>A sustained episode starting within this many seconds of the previous alert's end is merged into it.</summary>
    public int CooldownSeconds { get; set; } = 300;
}

public sealed class ValidationOptions
{
    /// <summary>Physically plausible range per metric; values outside are rejected as invalid data.</summary>
    public Dictionary<string, RangeOptions> MetricLimits { get; } = new(StringComparer.Ordinal);

    public MetricLimits ToMetricLimits() =>
        new(MetricLimits.ToDictionary(l => l.Key, l => new ValueRange(l.Value.Min, l.Value.Max), StringComparer.Ordinal));
}

public sealed class RangeOptions
{
    public double Min { get; set; }

    public double Max { get; set; }
}