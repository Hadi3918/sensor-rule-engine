using SensorRules.Domain.Entities;
using SensorRules.Domain.Rules.Operators;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Tests.Rules;

public sealed class OperatorRegistryTests
{
    private readonly OperatorRegistry _registry = new(BuiltInOperators.Create());

    [Theory]
    [InlineData("GreaterThan")]
    [InlineData("greaterthan")]
    [InlineData("BETWEEN")]
    public void Resolves_operator_names_case_insensitively(string name)
    {
        _registry.TryGet(name, out var op).Should().BeTrue();
        op!.Name.Should().BeEquivalentTo(name);
    }

    [Fact]
    public void Unknown_name_is_not_resolved()
    {
        _registry.TryGet("RoughlyAbove", out _).Should().BeFalse();
    }

    [Fact]
    public void Contains_every_built_in_operator()
    {
        _registry.Names.Should().BeEquivalentTo(
            OperatorNames.GreaterThan,
            OperatorNames.GreaterThanOrEqual,
            OperatorNames.LessThan,
            OperatorNames.LessThanOrEqual,
            OperatorNames.Equal,
            OperatorNames.Between,
            OperatorNames.SustainedAbove);
    }

    [Fact]
    public void Two_operators_with_the_same_name_are_a_configuration_error()
    {
        var act = () => new OperatorRegistry([new GreaterThanOperator(), new GreaterThanOperator()]);

        act.Should().Throw<ArgumentException>().WithMessage("*GreaterThan*");
    }
}