using SensorRules.Domain.Entities;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Rules.Operators;

/// <summary>
/// Violated when the value equals <c>threshold</c> within <c>tolerance</c>.
/// Floating-point readings are rarely bit-identical, so equality is always tolerance-based.
/// </summary>
public sealed class EqualOperator : IReadingOperator
{
    /// <summary>Applied when a rule does not specify <c>tolerance</c>.</summary>
    public const double DefaultTolerance = 1e-9;

    public string Name => GetName();

    private string GetName()
    {
        return OperatorNames.Equal;
    }

    public IReadOnlyList<string> ValidateDefinition(RuleParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        var errors = new List<string>();
        ParameterChecks.RequireFinite(errors, parameters.Threshold, "threshold");

        if (parameters.Tolerance is { } tolerance && (!double.IsFinite(tolerance) || tolerance < 0))
        {
            errors.Add("'tolerance' must be a finite, non-negative number");
        }

        return errors;
    }

    public string DescribeCondition(RuleParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        return $"value = {ParameterChecks.Format(Threshold(parameters))} (±{ParameterChecks.Format(Tolerance(parameters))})";
    }

    public bool IsViolatedBy(RuleParameters parameters, double value)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        return Math.Abs(value - Threshold(parameters)) <= Tolerance(parameters);
    }

    private static double Tolerance(RuleParameters parameters) => parameters.Tolerance ?? DefaultTolerance;

    private double Threshold(RuleParameters parameters) =>
        ParameterChecks.Required(parameters.Threshold, "threshold", Name);
}