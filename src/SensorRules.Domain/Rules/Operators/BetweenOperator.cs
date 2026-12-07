using SensorRules.Domain.Entities;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Rules.Operators;

/// <summary>Violated when <c>min ≤ value ≤ max</c> (both bounds inclusive).</summary>
public sealed class BetweenOperator : IReadingOperator
{
    public string Name => GetName();

    private string GetName()
    {
        return OperatorNames.Between;
    }

    public IReadOnlyList<string> ValidateDefinition(RuleParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        var errors = new List<string>();
        ParameterChecks.RequireFinite(errors, parameters.Min, "min");
        ParameterChecks.RequireFinite(errors, parameters.Max, "max");

        if (errors.Count == 0 && parameters.Min > parameters.Max)
        {
            errors.Add("'min' must not be greater than 'max'");
        }

        return errors;
    }

    public string DescribeCondition(RuleParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        var (min, max) = Bounds(parameters);
        return $"value in [{ParameterChecks.Format(min)}, {ParameterChecks.Format(max)}]";
    }

    public bool IsViolatedBy(RuleParameters parameters, double value)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        var (min, max) = Bounds(parameters);
        return value >= min && value <= max;
    }

    private (double Min, double Max) Bounds(RuleParameters parameters) => (
        ParameterChecks.Required(parameters.Min, "min", Name),
        ParameterChecks.Required(parameters.Max, "max", Name));
}