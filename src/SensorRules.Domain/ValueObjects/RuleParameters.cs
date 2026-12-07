using SensorRules.Domain.Entities;

namespace SensorRules.Domain.ValueObjects;

/// <summary>
/// The operator-specific values of a rule. Which ones are required is decided by the operator
/// (<see cref="Rules.Operators.IRuleOperator.ValidateDefinition"/>), so new operators need no model change.
/// </summary>
public sealed record RuleParameters(
    double? Threshold = null,
    double? Min = null,
    double? Max = null,
    double? DurationSeconds = null,
    double? Tolerance = null);