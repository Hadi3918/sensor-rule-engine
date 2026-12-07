using SensorRules.Domain.Entities;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Rules.Operators;

/// <summary>Base for single-threshold comparisons; a subclass only supplies the comparison.</summary>
public abstract class ThresholdOperator : IReadingOperator
{
    public abstract string Name { get; }

    protected abstract string Symbol { get; }

    public IReadOnlyList<string> ValidateDefinition(RuleParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        var errors = new List<string>();
        ParameterChecks.RequireFinite(errors, parameters.Threshold, "threshold");
        return errors;
    }

    public string DescribeCondition(RuleParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        return $"value {Symbol} {ParameterChecks.Format(Threshold(parameters))}";
    }

    public bool IsViolatedBy(RuleParameters parameters, double value)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        return Compare(value, Threshold(parameters));
    }

    protected abstract bool Compare(double value, double threshold);

    private double Threshold(RuleParameters parameters) =>
        ParameterChecks.Required(parameters.Threshold, "threshold", Name);
}

public sealed class GreaterThanOperator : ThresholdOperator
{
    public override string Name => GetName();

    private string GetName()
    {
        return OperatorNames.GreaterThan;
    }

    protected override string Symbol => GetSymbol();

    private string GetSymbol()
    {
        return ">";
    }

    protected override bool Compare(double value, double threshold) => value > threshold;
}

public sealed class GreaterThanOrEqualOperator : ThresholdOperator
{
    public override string Name => GetName();

    private string GetName()
    {
        return OperatorNames.GreaterThanOrEqual;
    }

    protected override string Symbol => GetSymbol();

    private string GetSymbol()
    {
        return ">=";
    }

    protected override bool Compare(double value, double threshold) => value >= threshold;
}

public sealed class LessThanOperator : ThresholdOperator
{
    public override string Name => GetName();

    private string GetName()
    {
        return OperatorNames.LessThan;
    }

    protected override string Symbol => GetSymbol();

    private string GetSymbol()
    {
        return "<";
    }

    protected override bool Compare(double value, double threshold) => value < threshold;
}

public sealed class LessThanOrEqualOperator : ThresholdOperator
{
    public override string Name => GetName();

    private string GetName()
    {
        return OperatorNames.LessThanOrEqual;
    }

    protected override string Symbol => GetSymbol();

    private string GetSymbol()
    {
        return "<=";
    }

    protected override bool Compare(double value, double threshold) => value <= threshold;
}