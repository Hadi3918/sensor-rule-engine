using SensorRules.Domain.Entities;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Rules.Operators;

/// <summary>
/// An operator gives a rule its meaning. New operators are added by implementing one of the
/// derived interfaces and registering the class; no existing evaluation code changes (Open/Closed).
/// </summary>
/// <remarks>
/// <b>Semantics:</b> a rule's condition describes the <em>faulty</em> state — the rule is violated
/// when the condition holds (e.g. <c>GreaterThan 74</c> is violated by 74.85). This matches
/// <c>SustainedAbove</c>, which the task defines as violated while the value stays above the threshold.
/// </remarks>
public interface IRuleOperator
{
    /// <summary>The name used in <c>rules.json</c>, e.g. <c>GreaterThan</c>.</summary>
    string Name { get; }

    /// <summary>Checks that a rule supplies the parameters this operator needs.</summary>
    /// <returns>Human-readable problems; empty when the definition is usable.</returns>
    IReadOnlyList<string> ValidateDefinition(RuleParameters parameters);

    /// <summary>The violation condition in words, e.g. <c>value &gt; 74</c>; used in violation reasons.</summary>
    string DescribeCondition(RuleParameters parameters);
}

/// <summary>A stateless operator: each reading is judged on its own value.</summary>
public interface IReadingOperator : IRuleOperator
{
    /// <summary>Whether <paramref name="value"/> violates a rule with <paramref name="parameters"/>.</summary>
    /// <remarks>Only called with parameters that passed <see cref="IRuleOperator.ValidateDefinition"/>.</remarks>
    bool IsViolatedBy(RuleParameters parameters, double value);
}