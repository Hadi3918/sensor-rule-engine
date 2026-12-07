using SensorRules.Domain.Readings;
using SensorRules.Domain.Rules;

namespace SensorRules.Domain.Evaluation;

public enum ReadingStatus
{
    /// <summary>Satisfies every applicable enabled rule (or no rule applies).</summary>
    Acceptable,

    /// <summary>Violates at least one applicable enabled rule.</summary>
    Unacceptable,
}

/// <summary>Why a reading violates a rule.</summary>
public sealed record Violation(RuleId RuleId, string RuleName, string OperatorName, double ActualValue, string Reason);

/// <summary>The outcome of evaluating one rule against one reading.</summary>
public sealed record RuleEvaluation(ReadingKey Reading, RuleId RuleId, Violation? Violation)
{
    public bool Violated => Violation is not null;
}

public sealed record ClassifiedReading(SensorReading Reading, ReadingStatus Status, IReadOnlyList<Violation> Violations);

/// <summary>Everything the engine derived for one series.</summary>
/// <param name="Series">The series evaluated.</param>
/// <param name="Readings">Every reading, classified, in event-time order.</param>
/// <param name="Evaluations">One entry per (reading, applicable rule) pair.</param>
/// <param name="Episodes">Episodes found by stateful operators, qualifying or not.</param>
public sealed record SeriesResult(
    SeriesKey Series,
    IReadOnlyList<ClassifiedReading> Readings,
    IReadOnlyList<RuleEvaluation> Evaluations,
    IReadOnlyList<SustainedEpisode> Episodes)
{
    public int AcceptableCount => Readings.Count(r => r.Status == ReadingStatus.Acceptable);

    public int UnacceptableCount => Readings.Count - AcceptableCount;

    public int ViolationCount => Evaluations.Count(e => e.Violated);
}
