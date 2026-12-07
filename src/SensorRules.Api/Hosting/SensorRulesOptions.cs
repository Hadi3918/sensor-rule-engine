using SensorRules.Domain.Ingestion;

namespace SensorRules.Api.Hosting;

/// <summary>The <c>SensorRules</c> configuration section. Relative paths are resolved from the working directory.</summary>
internal sealed class SensorRulesOptions
{
    public const string Section = "SensorRules";

    public string InputPath { get; set; } = "data/readings.jsonl";

    public string RulesPath { get; set; } = "data/rules.json";

    public string DatabasePath { get; set; } = "data/sensor-rules.db";

    /// <summary>Process <see cref="InputPath"/> once before the API starts serving.</summary>
    public bool RunOnStartup { get; set; }

    public AlertingOptions Alerting { get; set; } = new();

    public ValidationOptions Validation { get; set; } = new();
}

internal sealed class AlertingOptions
{
    /// <summary>A sustained episode starting within this many seconds of the previous alert's end is merged into it.</summary>
    public int CooldownSeconds { get; set; } = 300;
}

internal sealed class ValidationOptions
{
    /// <summary>Physically plausible range per metric; values outside are rejected as invalid data.</summary>
    public Dictionary<string, RangeOptions> MetricLimits { get; } = new(StringComparer.Ordinal);

    public MetricLimits ToMetricLimits() =>
        new(MetricLimits.ToDictionary(l => l.Key, l => new ValueRange(l.Value.Min, l.Value.Max), StringComparer.Ordinal));
}

internal sealed class RangeOptions
{
    public double Min { get; set; }

    public double Max { get; set; }
}
