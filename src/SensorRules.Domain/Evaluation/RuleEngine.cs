using System.Globalization;
using SensorRules.Domain.Entities;
using SensorRules.Domain.Rules;
using SensorRules.Domain.Rules.Operators;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Evaluation;

/// <summary>
/// Evaluates rules one series at a time and classifies every reading.
/// It depends only on the two operator contracts, never on concrete operators, so new operators
/// plug in without changes here.
/// </summary>
/// <remarks>
/// The series is sorted by <c>(ts, seq)</c> before any operator sees it, which makes the result a
/// pure function of the set of readings and the rules: input order is irrelevant.
/// A reading to which no enabled rule applies is acceptable.
/// Cost per series: O(n log n) for the sort plus O(n · r) for r applicable rules.
/// </remarks>
public sealed class RuleEngine
{
    /// <summary>Evaluates every series in <paramref name="readings"/>, in a stable series order.</summary>
    public IReadOnlyList<SeriesResult> EvaluateAll(IEnumerable<SensorReading> readings, RuleSet rules)
    {
        ArgumentNullException.ThrowIfNull(readings);
        return readings
            .GroupBy(r => r.Series)
            .OrderBy(g => g.Key.DeviceId, StringComparer.Ordinal)
            .ThenBy(g => g.Key.Metric, StringComparer.Ordinal)
            .Select(g => EvaluateSeries(g.Key, g, rules))
            .ToList();
    }

    public SeriesResult EvaluateSeries(SeriesKey series, IEnumerable<SensorReading> readings, RuleSet rules)
    {
        ArgumentNullException.ThrowIfNull(readings);
        ArgumentNullException.ThrowIfNull(rules);

        var ordered = SeriesOrder.Sort(readings);
        if (ordered.FirstOrDefault(r => r.Series != series) is { } stray)
        {
            throw new ArgumentException($"Reading {stray.Key} does not belong to series {series}.", nameof(readings));
        }

        var violationsByReading = ordered.ToDictionary(r => r.Key, _ => new List<Violation>());
        var evaluations = new List<RuleEvaluation>();
        var episodes = new List<SustainedEpisode>();

        foreach (var bound in rules.ApplicableTo(series))
        {
            var outcomes = bound.Operator switch
            {
                IReadingOperator op => EvaluatePerReading(bound.Rule, op, ordered),
                ISeriesOperator op => EvaluateSeriesOperator(bound.Rule, op, ordered, episodes),
                var op => throw new InvalidOperationException(
                    $"Operator {op.Name} implements neither {nameof(IReadingOperator)} nor {nameof(ISeriesOperator)}."),
            };

            foreach (var evaluation in outcomes)
            {
                evaluations.Add(evaluation);
                if (evaluation.Violation is { } violation)
                {
                    violationsByReading[evaluation.Reading].Add(violation);
                }
            }
        }

        var classified = ordered
            .Select(r => Classify(r, violationsByReading[r.Key]))
            .ToList();

        return new SeriesResult(series, classified, evaluations, episodes);
    }

    private static IEnumerable<RuleEvaluation> EvaluatePerReading(Rule rule, IReadingOperator op, List<SensorReading> ordered)
    {
        var condition = op.DescribeCondition(rule.Parameters);
        foreach (var reading in ordered)
        {
            Violation? violation = null;
            if (op.IsViolatedBy(rule.Parameters, reading.Value))
            {
                var reason = string.Create(
                    CultureInfo.InvariantCulture,
                    $"{reading.Metric} value {reading.Value:R} violates '{rule.Name}' ({condition})");
                violation = new Violation(rule.Id, rule.Name, rule.OperatorName, reading.Value, reason);
            }

            yield return new RuleEvaluation(reading.Key, rule.Id, violation);
        }
    }

    private static IEnumerable<RuleEvaluation> EvaluateSeriesOperator(
        Rule rule, ISeriesOperator op, List<SensorReading> ordered, List<SustainedEpisode> episodes)
    {
        var result = op.Evaluate(rule, ordered);
        episodes.AddRange(result.Episodes);

        return ordered.Select(reading => new RuleEvaluation(
            reading.Key,
            rule.Id,
            result.Violations.TryGetValue(reading.Key, out var reason)
                ? new Violation(rule.Id, rule.Name, rule.OperatorName, reading.Value, reason)
                : null));
    }

    private static ClassifiedReading Classify(SensorReading reading, List<Violation> violations) =>
        new(reading, violations.Count == 0 ? ReadingStatus.Acceptable : ReadingStatus.Unacceptable, violations);
}