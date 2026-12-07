using SensorRules.Domain.Entities;
using SensorRules.Domain.Evaluation;
using SensorRules.Domain.Rules;
using SensorRules.Domain.Rules.Operators;
using SensorRules.Domain.ValueObjects;
using static SensorRules.Domain.Tests.Evaluation.SeriesBuilder;

namespace SensorRules.Domain.Tests.Evaluation;

public sealed class RuleEngineTests
{
    private static readonly OperatorRegistry Registry = new(BuiltInOperators.Create());

    private readonly RuleEngine _engine = new();

    [Fact]
    public void Reading_with_no_applicable_rule_is_acceptable()
    {
        var series = Series((0, 1000));

        var result = _engine.EvaluateSeries(Pump01Temperature, series, RuleSet.Empty);

        result.Readings.Should().ContainSingle().Which.Status.Should().Be(ReadingStatus.Acceptable);
        result.Evaluations.Should().BeEmpty();
    }

    [Fact]
    public void Reading_is_unacceptable_when_any_applicable_rule_is_violated()
    {
        var rules = RuleSetOf(
            Stateless("GreaterThan", 74, "R-HIGH"),
            Stateless("GreaterThan", 90, "R-VERY-HIGH"));
        var series = Series((0, 70), (10, 80), (20, 95));

        var result = _engine.EvaluateSeries(Pump01Temperature, series, rules);

        result.Readings.Select(r => r.Status).Should().Equal(
            ReadingStatus.Acceptable, ReadingStatus.Unacceptable, ReadingStatus.Unacceptable);
        result.Readings[1].Violations.Select(v => v.RuleId.Value).Should().Equal("R-HIGH");
        result.Readings[2].Violations.Select(v => v.RuleId.Value).Should().Equal("R-HIGH", "R-VERY-HIGH");
        result.Evaluations.Should().HaveCount(3 * 2, "every reading is evaluated against every applicable rule");
        result.ViolationCount.Should().Be(3);
        (result.AcceptableCount, result.UnacceptableCount).Should().Be((1, 2));
    }

    [Fact]
    public void Violation_identifies_the_rule_and_explains_why()
    {
        var rules = RuleSetOf(Stateless("GreaterThan", 74, "R-HIGH"));

        var violation = _engine.EvaluateSeries(Pump01Temperature, Series((0, 74.85)), rules)
            .Readings.Single().Violations.Single();

        violation.Should().Be(new Violation(
            new RuleId("R-HIGH"), "Rule R-HIGH", "GreaterThan", 74.85,
            "temperature value 74.85 violates 'Rule R-HIGH' (value > 74)"));
    }

    [Fact]
    public void Disabled_and_non_applicable_rules_are_not_evaluated()
    {
        var rules = RuleSetOf(
            Stateless("GreaterThan", 0, "R-DISABLED", enabled: false),
            Stateless("GreaterThan", 0, "R-OTHER-DEVICE", deviceId: "PUMP-02"),
            Stateless("GreaterThan", 0, "R-THIS-DEVICE", deviceId: "PUMP-01"));

        var result = _engine.EvaluateSeries(Pump01Temperature, Series((0, 50)), rules);

        result.Evaluations.Select(e => e.RuleId.Value).Should().Equal("R-THIS-DEVICE");
    }

    [Fact]
    public void Stateful_and_stateless_rules_combine_per_reading()
    {
        var rules = RuleSetOf(SustainedAbove(80, 20), Stateless("GreaterThan", 85, "R-SPIKE"));
        var series = Series((0, 81), (10, 86), (20, 82), (30, 70), (40, 86));

        var result = _engine.EvaluateSeries(Pump01Temperature, series, rules);

        result.Readings.Select(r => r.Violations.Count).Should().Equal(1, 2, 1, 0, 1);
        result.Episodes.Should().HaveCount(2);
        result.Episodes.Count(e => e.Qualifies).Should().Be(1);
    }

    [Fact]
    public void Result_does_not_depend_on_input_order()
    {
        var rules = RuleSetOf(SustainedAbove(80, 30), Stateless("LessThan", 60, "R-LOW"));
        var points = new List<(int, double)>();
        for (var t = 0; t < 600; t += 10)
        {
            // Two qualifying episodes, one short one, a dip below 60 and a 40 s gap in the data.
            var value = t switch
            {
                >= 50 and < 150 => 85,
                >= 200 and < 220 => 90,
                >= 300 and < 400 => 81,
                >= 450 and < 470 => 55,
                _ => 70,
            };
            if (t is not (330 or 340 or 350))
            {
                points.Add((t, value));
            }
        }

        var ordered = Series(points.ToArray());
        ordered.Add(Reading(Pump01Temperature, 100, 70, seq: 1000)); // same instant as another reading, higher seq
        var expected = _engine.EvaluateSeries(Pump01Temperature, ordered, rules);

        expected.Episodes.Count(e => e.Qualifies).Should().BeGreaterThan(1, "the scenario must exercise episodes");

        for (var seed = 1; seed <= 10; seed++)
        {
            var actual = _engine.EvaluateSeries(Pump01Temperature, Shuffled(ordered, seed), rules);

            actual.Should().BeEquivalentTo(
                expected,
                options => options.ComparingRecordsByMembers().WithStrictOrdering(),
                $"shuffle seed {seed}");
        }
    }

    [Fact]
    public void Readings_are_returned_in_event_time_order()
    {
        var result = _engine.EvaluateSeries(Pump01Temperature, Series((20, 1), (0, 1), (10, 1)), RuleSet.Empty);

        result.Readings.Select(r => r.Reading.Timestamp).Should().BeInAscendingOrder();
    }

    [Fact]
    public void Reading_from_another_series_is_rejected()
    {
        var stray = Reading(new SeriesKey("PUMP-02", "temperature"), 0, 1, 1);

        var act = () => _engine.EvaluateSeries(Pump01Temperature, [stray], RuleSet.Empty);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void All_series_are_evaluated_independently_in_a_stable_order()
    {
        var pump02 = new SeriesKey("PUMP-02", "temperature");
        var readings = Series(pump02, (0, 81), (10, 81), (20, 81), (30, 81))
            .Concat(Series((0, 81), (10, 70), (20, 81), (30, 70)));
        var rules = RuleSetOf(SustainedAbove(80, 30, deviceId: null));

        var results = _engine.EvaluateAll(readings, rules);

        results.Select(r => r.Series).Should().Equal(Pump01Temperature, pump02);
        results[0].UnacceptableCount.Should().Be(0, "PUMP-01 never stays above 80 long enough");
        results[1].UnacceptableCount.Should().Be(4, "state is tracked per series, not shared across devices");
    }

    [Fact]
    public void An_operator_that_is_neither_per_reading_nor_per_series_is_rejected_loudly()
    {
        var rule = Stateless(OperatorNames.GreaterThan, 70, "R-ODD") with { OperatorName = "Odd" };
        var rules = new RuleSet([new BoundRule(rule, new UnsupportedOperator())]);

        var act = () => _engine.EvaluateSeries(Pump01Temperature, Series((0, 80)), rules);

        act.Should().Throw<InvalidOperationException>().WithMessage("*Odd*neither*");
    }

    [Fact]
    public void Readings_of_another_series_are_rejected()
    {
        var other = Series(new SeriesKey("PUMP-02", "temperature"), (0, 80));

        var act = () => _engine.EvaluateSeries(Pump01Temperature, other, RuleSet.Empty);

        act.Should().Throw<ArgumentException>().WithMessage("*does not belong*");
    }

    private sealed class UnsupportedOperator : IRuleOperator
    {
        public string Name => "Odd";

        public IReadOnlyList<string> ValidateDefinition(RuleParameters parameters) => [];

        public string DescribeCondition(RuleParameters parameters) => "odd";
    }

    private static RuleSet RuleSetOf(params Rule[] rules) =>
        new(rules.Select(rule => Registry.TryGet(rule.OperatorName, out var op)
            ? new BoundRule(rule, op)
            : throw new InvalidOperationException(rule.OperatorName)));
}