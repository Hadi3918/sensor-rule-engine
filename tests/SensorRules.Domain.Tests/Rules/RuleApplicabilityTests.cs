using SensorRules.Domain.Entities;
using SensorRules.Domain.Rules;
using SensorRules.Domain.Rules.Operators;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Tests.Rules;

public sealed class RuleApplicabilityTests
{
    private static readonly SeriesKey Pump01Temperature = new("PUMP-01", "temperature");

    [Fact]
    public void Rule_for_a_specific_device_applies_only_to_that_device()
    {
        var rule = Rule(deviceId: "PUMP-01");

        rule.AppliesTo(Pump01Temperature).Should().BeTrue();
        rule.AppliesTo(new SeriesKey("PUMP-02", "temperature")).Should().BeFalse();
    }

    [Fact]
    public void Rule_without_a_device_applies_to_every_device_with_the_metric()
    {
        var rule = Rule(deviceId: null);

        rule.AppliesTo(Pump01Temperature).Should().BeTrue();
        rule.AppliesTo(new SeriesKey("FAN-03", "temperature")).Should().BeTrue();
        rule.AppliesTo(new SeriesKey("FAN-03", "vibration")).Should().BeFalse();
    }

    [Fact]
    public void Disabled_rule_applies_to_nothing()
    {
        Rule(deviceId: null, enabled: false).AppliesTo(Pump01Temperature).Should().BeFalse();
    }

    [Fact]
    public void Matching_is_case_sensitive()
    {
        Rule(deviceId: "pump-01").AppliesTo(Pump01Temperature).Should().BeFalse();
        Rule(deviceId: null, metric: "Temperature").AppliesTo(Pump01Temperature).Should().BeFalse();
    }

    [Fact]
    public void Rule_set_returns_enabled_applicable_rules_in_seed_order()
    {
        var specific = Bound(Rule(id: "a", deviceId: "PUMP-01"));
        var general = Bound(Rule(id: "b", deviceId: null));
        var disabled = Bound(Rule(id: "c", deviceId: null, enabled: false));
        var otherMetric = Bound(Rule(id: "d", deviceId: null, metric: "pressure"));

        var ruleSet = new RuleSet([specific, general, disabled, otherMetric]);

        ruleSet.ApplicableTo(Pump01Temperature).Should().Equal(specific, general);
        ruleSet.All.Should().HaveCount(4);
        ruleSet.Enabled.Should().HaveCount(3);
        ruleSet.DisabledCount.Should().Be(1);
    }

    [Fact]
    public void Rule_set_rejects_duplicate_ids()
    {
        var act = () => new RuleSet([Bound(Rule(id: "x", deviceId: null)), Bound(Rule(id: "x", deviceId: "PUMP-01"))]);

        act.Should().Throw<ArgumentException>().WithMessage("*'x'*");
    }

    private static Rule Rule(string? deviceId, string id = "r1", bool enabled = true, string metric = "temperature") =>
        new(new RuleId(id), "Rule " + id, enabled, metric, deviceId, OperatorNames.GreaterThan, new RuleParameters(Threshold: 74));

    private static BoundRule Bound(Rule rule) => new(rule, new GreaterThanOperator());
}