using SensorRules.Domain.Entities;
using SensorRules.Domain.Rules;
using SensorRules.Domain.Rules.Operators;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Tests.Rules;

/// <summary>
/// Truth tables for every stateless operator, including exact boundaries. Rules describe the faulty
/// state, so <c>violated = true</c> means the condition holds. If the rule semantics ever change, only
/// these tables change.
/// </summary>
public sealed class StatelessOperatorTests
{
    private static readonly Dictionary<string, IReadingOperator> Operators =
        BuiltInOperators.Create().OfType<IReadingOperator>().ToDictionary(o => o.Name);

    [Theory]
    [InlineData(OperatorNames.GreaterThan, 74.0, 74.85, true)]
    [InlineData(OperatorNames.GreaterThan, 74.0, 74.0, false)]
    [InlineData(OperatorNames.GreaterThan, 74.0, 73.99, false)]
    [InlineData(OperatorNames.GreaterThanOrEqual, 6.0, 6.0, true)]
    [InlineData(OperatorNames.GreaterThanOrEqual, 6.0, 6.274, true)]
    [InlineData(OperatorNames.GreaterThanOrEqual, 6.0, 5.999, false)]
    [InlineData(OperatorNames.LessThan, 3.0, 2.853, true)]
    [InlineData(OperatorNames.LessThan, 3.0, 3.0, false)]
    [InlineData(OperatorNames.LessThan, 3.0, 3.1, false)]
    [InlineData(OperatorNames.LessThanOrEqual, 66.8, 66.8, true)]
    [InlineData(OperatorNames.LessThanOrEqual, 66.8, 66.548, true)]
    [InlineData(OperatorNames.LessThanOrEqual, 66.8, 66.801, false)]
    [InlineData(OperatorNames.GreaterThan, -5.0, -4.0, true)]
    public void Threshold_operators(string name, double threshold, double value, bool violated)
    {
        Operators[name].IsViolatedBy(new RuleParameters(Threshold: threshold), value).Should().Be(violated);
    }

    [Theory]
    [InlineData(9.2, true)] // inclusive lower bound
    [InlineData(9.3, true)]
    [InlineData(9.4, true)] // inclusive upper bound
    [InlineData(9.19, false)]
    [InlineData(9.41, false)]
    public void Between_is_inclusive_at_both_ends(double value, bool violated)
    {
        Operators[OperatorNames.Between].IsViolatedBy(new RuleParameters(Min: 9.2, Max: 9.4), value).Should().Be(violated);
    }

    [Theory]
    [InlineData(0.0, null, true)]
    [InlineData(1e-10, null, true)] // within default tolerance
    [InlineData(1e-6, null, false)]
    [InlineData(0.05, 0.1, true)]
    [InlineData(-0.1, 0.1, true)] // tolerance bound is inclusive
    [InlineData(0.11, 0.1, false)]
    public void Equal_uses_a_tolerance(double value, double? tolerance, bool violated)
    {
        var parameters = new RuleParameters(Threshold: 0.0, Tolerance: tolerance);

        Operators[OperatorNames.Equal].IsViolatedBy(parameters, value).Should().Be(violated);
    }

    [Fact]
    public void Equal_handles_values_that_are_not_bit_identical()
    {
        var parameters = new RuleParameters(Threshold: 0.3);

        Operators[OperatorNames.Equal].IsViolatedBy(parameters, 0.1 + 0.2).Should().BeTrue();
    }

    [Theory]
    [InlineData(OperatorNames.GreaterThan, "value > 74")]
    [InlineData(OperatorNames.GreaterThanOrEqual, "value >= 74")]
    [InlineData(OperatorNames.LessThan, "value < 74")]
    [InlineData(OperatorNames.LessThanOrEqual, "value <= 74")]
    [InlineData(OperatorNames.Equal, "value = 74 (±1E-09)")]
    public void Conditions_are_described_for_violation_reasons(string name, string expected)
    {
        Operators[name].DescribeCondition(new RuleParameters(Threshold: 74)).Should().Be(expected);
    }

    [Fact]
    public void Between_condition_is_described_with_its_bounds()
    {
        Operators[OperatorNames.Between].DescribeCondition(new RuleParameters(Min: 9.2, Max: 9.4))
            .Should().Be("value in [9.2, 9.4]");
    }

    [Theory]
    [InlineData(OperatorNames.GreaterThan)]
    [InlineData(OperatorNames.GreaterThanOrEqual)]
    [InlineData(OperatorNames.LessThan)]
    [InlineData(OperatorNames.LessThanOrEqual)]
    [InlineData(OperatorNames.Equal)]
    public void Threshold_is_required(string name)
    {
        Operators[name].ValidateDefinition(new RuleParameters()).Should().ContainSingle().Which.Should().Contain("threshold");
        Operators[name].ValidateDefinition(new RuleParameters(Threshold: double.NaN)).Should().ContainSingle();
        Operators[name].ValidateDefinition(new RuleParameters(Threshold: 1)).Should().BeEmpty();
    }

    [Fact]
    public void Between_requires_ordered_finite_bounds()
    {
        var between = Operators[OperatorNames.Between];

        between.ValidateDefinition(new RuleParameters(Min: 1)).Should().ContainSingle().Which.Should().Contain("max");
        between.ValidateDefinition(new RuleParameters(Max: 1)).Should().ContainSingle().Which.Should().Contain("min");
        between.ValidateDefinition(new RuleParameters(Min: 2, Max: 1)).Should().ContainSingle().Which.Should().Contain("greater");
        between.ValidateDefinition(new RuleParameters(Min: 1, Max: 1)).Should().BeEmpty();
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(double.PositiveInfinity)]
    public void Equal_rejects_an_invalid_tolerance(double tolerance)
    {
        Operators[OperatorNames.Equal].ValidateDefinition(new RuleParameters(Threshold: 0, Tolerance: tolerance))
            .Should().ContainSingle().Which.Should().Contain("tolerance");
    }

    [Fact]
    public void Evaluating_an_unvalidated_definition_is_a_programming_error()
    {
        var act = () => Operators[OperatorNames.GreaterThan].IsViolatedBy(new RuleParameters(), 1);

        act.Should().Throw<InvalidOperationException>();
    }
}