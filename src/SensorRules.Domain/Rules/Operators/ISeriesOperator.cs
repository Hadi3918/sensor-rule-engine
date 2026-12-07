using SensorRules.Domain.Entities;
using SensorRules.Domain.Evaluation;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Rules.Operators;

/// <summary>
/// A stateful operator: whether a reading violates the rule depends on the readings around it in
/// event time. It sees the whole series at once, ordered by <c>(ts, seq)</c>, so its result cannot
/// depend on the order in which readings arrived.
/// </summary>
public interface ISeriesOperator : IRuleOperator
{
    /// <param name="rule">A rule whose definition passed <see cref="IRuleOperator.ValidateDefinition"/>.</param>
    /// <param name="orderedSeries">All readings of one series, sorted by timestamp then seq.</param>
    SeriesEvaluation Evaluate(Rule rule, IReadOnlyList<SensorReading> orderedSeries);
}

/// <param name="Violations">Reason per violating reading; readings not listed satisfy the rule.</param>
/// <param name="Episodes">Every episode found, qualifying or not; qualifying ones become alerts.</param>
public sealed record SeriesEvaluation(
    IReadOnlyDictionary<ReadingKey, string> Violations,
    IReadOnlyList<SustainedEpisode> Episodes)
{
    public static SeriesEvaluation Empty { get; } = new(new Dictionary<ReadingKey, string>(), []);
}