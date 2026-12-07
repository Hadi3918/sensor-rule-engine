using SensorRules.Domain.Readings;

namespace SensorRules.Domain.Rules;

public readonly record struct RuleId(string Value)
{
    public override string ToString() => Value;
}

/// <summary>
/// The operator-specific values of a rule. Which ones are required is decided by the operator
/// (<see cref="Operators.IRuleOperator.ValidateDefinition"/>), so new operators need no model change.
/// </summary>
public sealed record RuleParameters(
    double? Threshold = null,
    double? Min = null,
    double? Max = null,
    double? DurationSeconds = null,
    double? Tolerance = null);

/// <summary>A business rule loaded from seed data. Adding, enabling or disabling a rule is a data change only.</summary>
/// <param name="Id">Stable identifier; alert and evaluation keys depend on it.</param>
/// <param name="Name">Human-readable name used in violation reasons.</param>
/// <param name="Enabled">Disabled rules are loaded and reported but never evaluated.</param>
/// <param name="Metric">The metric the rule applies to.</param>
/// <param name="DeviceId">The device the rule applies to, or <c>null</c> for every device reporting <paramref name="Metric"/>.</param>
/// <param name="OperatorName">Name of the operator, resolved through the operator registry.</param>
/// <param name="Parameters">Operator-specific values.</param>
public sealed record Rule(
    RuleId Id,
    string Name,
    bool Enabled,
    string Metric,
    string? DeviceId,
    string OperatorName,
    RuleParameters Parameters)
{
    /// <summary>
    /// A rule applies to a series when it is enabled, targets the series' metric, and either targets
    /// no specific device or exactly the series' device. Comparisons are ordinal (case-sensitive).
    /// </summary>
    public bool AppliesTo(SeriesKey series) =>
        Enabled
        && string.Equals(Metric, series.Metric, StringComparison.Ordinal)
        && (DeviceId is null || string.Equals(DeviceId, series.DeviceId, StringComparison.Ordinal));

    public string Scope => DeviceId is null ? $"{Metric} on all devices" : $"{DeviceId}/{Metric}";
}
