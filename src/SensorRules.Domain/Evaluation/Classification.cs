using SensorRules.Domain.Entities;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Evaluation;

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
    public int AcceptableCount => GetAcceptableCount();

    private int GetAcceptableCount()
    {
        return Readings.Count(r => r.Status == ReadingStatus.Acceptable);
    }

    public int UnacceptableCount => CalculateUnacceptableCount();

    private int CalculateUnacceptableCount()
    {
        return Readings.Count - AcceptableCount;
    }

    public int ViolationCount => GetViolationCount();

    private int GetViolationCount()
    {
        return Evaluations.Count(e => e.Violated);
    }
}