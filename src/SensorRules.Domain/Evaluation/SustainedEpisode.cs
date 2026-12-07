using SensorRules.Domain.Readings;
using SensorRules.Domain.Rules;

namespace SensorRules.Domain.Evaluation;

/// <summary>
/// A maximal run of consecutive readings (in event time) for which a sustained condition holds.
/// </summary>
/// <param name="RuleId">The rule whose condition held.</param>
/// <param name="Series">The series the episode occurred in.</param>
/// <param name="StartTs">Timestamp of the first reading that crossed the threshold.</param>
/// <param name="LastViolatingTs">Timestamp of the last reading still beyond the threshold.</param>
/// <param name="EndTs">
/// Timestamp of the reading that dropped back to or below the threshold; when the data ends first,
/// the last observed timestamp of the series (and <paramref name="IsOpen"/> is <c>true</c>).
/// </param>
/// <param name="IsOpen">The condition still held at the end of the observed data.</param>
/// <param name="Peak">Most extreme value during the episode.</param>
/// <param name="PeakTs">Timestamp of the first reading with <paramref name="Peak"/>.</param>
/// <param name="ReadingCount">Readings in the episode.</param>
/// <param name="RequiredDuration">Minimum duration for the episode to count as a violation.</param>
public sealed record SustainedEpisode(
    RuleId RuleId,
    SeriesKey Series,
    DateTimeOffset StartTs,
    DateTimeOffset LastViolatingTs,
    DateTimeOffset EndTs,
    bool IsOpen,
    double Peak,
    DateTimeOffset PeakTs,
    int ReadingCount,
    TimeSpan RequiredDuration)
{
    /// <summary>
    /// How long the condition is known to have held: from the first to the last reading beyond the threshold.
    /// The time until the closing reading is not counted, because the value may have dropped at any point in it.
    /// </summary>
    public TimeSpan Duration => LastViolatingTs - StartTs;

    /// <summary>Whether the condition held long enough to be a violation (inclusive).</summary>
    public bool Qualifies => Duration >= RequiredDuration;
}
