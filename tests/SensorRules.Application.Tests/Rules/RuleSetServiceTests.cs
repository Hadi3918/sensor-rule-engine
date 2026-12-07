using Microsoft.Extensions.Logging.Abstractions;
using SensorRules.Application.Abstractions.External;
using SensorRules.Application.Services.Rules;
using SensorRules.Domain.Entities;
using SensorRules.Domain.Rules;
using SensorRules.Domain.Rules.Operators;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Application.Tests.Rules;

public sealed class RuleSetServiceTests
{
    private readonly RuleSetService _loader = new(new OperatorRegistry(BuiltInOperators.Create()), NullLogger<RuleSetService>.Instance);

    private static RuleDefinition Valid(string? id = "R-1") => new()
    {
        Id = id,
        Name = "Temperature high",
        Enabled = true,
        Metric = "temperature",
        DeviceId = "PUMP-01",
        Operator = "GreaterThan",
        Threshold = 74,
    };

    [Fact]
    public void Valid_definition_is_bound_to_its_operator()
    {
        var result = _loader.Load([Valid()]);

        result.Rejected.Should().BeEmpty();
        var bound = result.RuleSet.All.Should().ContainSingle().Subject;
        bound.Operator.Should().BeOfType<GreaterThanOperator>();
        bound.Rule.Should().Be(new Rule(
            new RuleId("R-1"), "Temperature high", true, "temperature", "PUMP-01", "GreaterThan", new RuleParameters(Threshold: 74)));
    }

    [Fact]
    public void Operator_name_is_normalized_to_the_registered_spelling()
    {
        var result = _loader.Load([Valid() with { Operator = " greaterthan " }]);

        result.RuleSet.All.Single().Rule.OperatorName.Should().Be("GreaterThan");
    }

    public static TheoryData<string, RuleDefinition, string> InvalidDefinitions => new()
    {
        { "unknown operator", Valid() with { Operator = "RoughlyAbove" }, "unknown operator" },
        { "missing operator", Valid() with { Operator = null }, "'operator' is required" },
        { "missing metric", Valid() with { Metric = " " }, "'metric' is required" },
        { "missing name", Valid() with { Name = null }, "'name' is required" },
        { "missing threshold", Valid() with { Threshold = null }, "'threshold' is required" },
        { "between min > max", Valid() with { Operator = "Between", Threshold = null, Min = 5, Max = 1 }, "'min' must not be greater than 'max'" },
        { "unreadable entry", new RuleDefinition { Id = "R-1", FormatError = "rule entry cannot be read: bad" }, "cannot be read" },
    };

    [Theory]
    [MemberData(nameof(InvalidDefinitions))]
    public void Invalid_definition_is_rejected_and_the_rest_still_load(string scenario, RuleDefinition invalid, string expectedError)
    {
        var result = _loader.Load([invalid, Valid("R-2")]);

        result.RuleSet.All.Select(r => r.Id.Value).Should().Equal(["R-2"], scenario);
        var rejected = result.Rejected.Should().ContainSingle().Subject;
        rejected.Position.Should().Be(1);
        rejected.Errors.Should().Contain(e => e.Contains(expectedError, StringComparison.Ordinal), scenario);
    }

    [Fact]
    public void All_problems_of_a_definition_are_reported_together()
    {
        var result = _loader.Load([new RuleDefinition { Id = "bad", Operator = "GreaterThan" }]);

        result.Rejected.Single().Errors.Should().HaveCount(3, "name, metric and threshold are all missing");
    }

    [Fact]
    public void Duplicate_id_keeps_the_first_rule()
    {
        var result = _loader.Load([Valid("R-1"), Valid("R-1") with { Threshold = 99 }]);

        result.RuleSet.All.Single().Rule.Parameters.Threshold.Should().Be(74);
        result.Rejected.Single().Errors.Single().Should().Contain("already used");
    }

    [Fact]
    public void Missing_id_is_derived_deterministically_from_content()
    {
        var first = _loader.Load([Valid(id: null)]).RuleSet.All.Single().Id;
        var second = _loader.Load([Valid(id: null)]).RuleSet.All.Single().Id;
        var other = _loader.Load([Valid(id: null) with { Threshold = 75 }]).RuleSet.All.Single().Id;

        first.Value.Should().StartWith("auto-").And.HaveLength("auto-".Length + 12);
        second.Should().Be(first);
        other.Should().NotBe(first);
    }

    [Fact]
    public void Disabled_rule_is_loaded_but_not_enabled()
    {
        var result = _loader.Load([Valid() with { Enabled = false }]);

        result.RuleSet.All.Should().ContainSingle();
        result.RuleSet.Enabled.Should().BeEmpty();
        result.RuleSet.DisabledCount.Should().Be(1);
    }

    [Fact]
    public void Missing_enabled_flag_defaults_to_enabled()
    {
        _loader.Load([Valid() with { Enabled = null }]).RuleSet.Enabled.Should().ContainSingle();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Blank_device_means_all_devices(string? deviceId)
    {
        _loader.Load([Valid() with { DeviceId = deviceId }]).RuleSet.All.Single().Rule.DeviceId.Should().BeNull();
    }

    [Fact]
    public void Text_fields_are_trimmed()
    {
        var rule = _loader.Load([Valid() with { Id = " R-9 ", Name = " Hot ", Metric = " temperature ", DeviceId = " PUMP-01 " }])
            .RuleSet.All.Single().Rule;

        (rule.Id.Value, rule.Name, rule.Metric, rule.DeviceId).Should().Be(("R-9", "Hot", "temperature", "PUMP-01"));
    }
}