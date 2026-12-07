using SensorRules.Domain.Entities;
using SensorRules.Domain.Evaluation;
using SensorRules.Domain.Rules;
using SensorRules.Domain.Rules.Operators;
using SensorRules.Domain.ValueObjects;
using static SensorRules.Domain.Tests.Evaluation.SeriesBuilder;

namespace SensorRules.Domain.Tests.Evaluation;

/// <summary>
/// Demonstrates the Open/Closed claim: two operators defined only in this test project — one stateless,
/// one stateful — are registered and evaluated by the unchanged engine.
/// </summary>
public sealed class ExtensibilityTests
{
    [Fact]
    public void New_operators_work_without_changing_the_engine()
    {
        var registry = new OperatorRegistry([.. BuiltInOperators.Create(), new OutsideOperator(), new SustainedBelowOperator()]);
        var rules = new RuleSet(
        [
            Bind(registry, new Rule(new RuleId("R-OUT"), "Out of band", true, "temperature", null, "Outside", new RuleParameters(Min: 60, Max: 90))),
            Bind(registry, new Rule(new RuleId("R-COLD"), "Cold sustained", true, "temperature", null, "SustainedBelow", new RuleParameters(Threshold: 65, DurationSeconds: 20))),
        ]);
        var series = Series((0, 70), (10, 64), (20, 63), (30, 50), (40, 95));

        var result = new RuleEngine().EvaluateSeries(Pump01Temperature, series, rules);

        result.Readings.Select(r => r.Violations.Select(v => v.RuleId.Value)).Should().BeEquivalentTo(
            new[]
            {
                Array.Empty<string>(),
                ["R-COLD"],
                ["R-COLD"],
                ["R-OUT", "R-COLD"],
                ["R-OUT"],
            },
            options => options.WithStrictOrdering());
        result.Episodes.Should().ContainSingle(e => e.RuleId == new RuleId("R-COLD") && e.Qualifies);
    }

    private static BoundRule Bind(OperatorRegistry registry, Rule rule) =>
        registry.TryGet(rule.OperatorName, out var op) && op.ValidateDefinition(rule.Parameters).Count == 0
            ? new BoundRule(rule, op)
            : throw new InvalidOperationException(rule.OperatorName);

    /// <summary>Stateless example: violated outside [min, max].</summary>
    private sealed class OutsideOperator : IReadingOperator
    {
        public string Name => "Outside";

        public IReadOnlyList<string> ValidateDefinition(RuleParameters parameters) =>
            parameters.Min is null || parameters.Max is null ? ["'min' and 'max' are required"] : [];

        public string DescribeCondition(RuleParameters parameters) => $"value outside [{parameters.Min}, {parameters.Max}]";

        public bool IsViolatedBy(RuleParameters parameters, double value) => value < parameters.Min || value > parameters.Max;
    }

    /// <summary>Stateful example built on the shared run detector: the mirror image of SustainedAbove.</summary>
    private sealed class SustainedBelowOperator : ISeriesOperator
    {
        public string Name => "SustainedBelow";

        public IReadOnlyList<string> ValidateDefinition(RuleParameters parameters) =>
            parameters.Threshold is null || parameters.DurationSeconds is null ? ["'threshold' and 'durationSeconds' are required"] : [];

        public string DescribeCondition(RuleParameters parameters) => $"value < {parameters.Threshold} for {parameters.DurationSeconds}s";

        public SeriesEvaluation Evaluate(Rule rule, IReadOnlyList<SensorReading> orderedSeries)
        {
            var threshold = rule.Parameters.Threshold!.Value;
            var required = TimeSpan.FromSeconds(rule.Parameters.DurationSeconds!.Value);
            var violations = new Dictionary<ReadingKey, string>();
            var episodes = new List<SustainedEpisode>();

            foreach (var run in ConditionRuns.Find(orderedSeries, v => v < threshold))
            {
                var trough = orderedSeries.Skip(run.First).Take(run.Length).MinBy(r => r.Value)!;
                var episode = new SustainedEpisode(
                    rule.Id, orderedSeries[0].Series,
                    orderedSeries[run.First].Timestamp, orderedSeries[run.Last].Timestamp,
                    run.Closing is { } c ? orderedSeries[c].Timestamp : orderedSeries[^1].Timestamp,
                    run.Closing is null, trough.Value, trough.Timestamp, run.Length, required, PeakDirection.Lowest);
                episodes.Add(episode);

                if (episode.Qualifies)
                {
                    for (var i = run.First; i <= run.Last; i++)
                    {
                        violations[orderedSeries[i].Key] = "stayed below " + threshold;
                    }
                }
            }

            return new SeriesEvaluation(violations, episodes);
        }
    }
}