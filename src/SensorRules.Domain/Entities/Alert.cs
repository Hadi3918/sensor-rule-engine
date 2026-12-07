using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Entities;

/// <summary>
/// One alert for a sustained violation. It covers one episode, plus any later episodes of the same
/// rule and series that began within the cooldown after it ended.
/// </summary>
/// <param name="Id">Deterministic identity (see <see cref="AlertId.From"/>).</param>
/// <param name="RuleId">The violated rule.</param>
/// <param name="Series">Device and metric.</param>
/// <param name="StartTs">When the sustained condition began (first episode start).</param>
/// <param name="EndTs">When it ended (last merged episode end), or the end of the observed data.</param>
/// <param name="IsOpen">The condition still held at the end of the observed data.</param>
/// <param name="Peak">Most extreme value across all merged episodes (highest for "above" conditions).</param>
/// <param name="PeakTs">When <paramref name="Peak"/> was first observed.</param>
/// <param name="EpisodeCount">Episodes represented; more than one means later ones were suppressed by the cooldown.</param>
/// <param name="RaisedAtTs">Event time at which the first episode reached the required duration.</param>
public sealed record Alert(
    AlertId Id,
    RuleId RuleId,
    SeriesKey Series,
    DateTimeOffset StartTs,
    DateTimeOffset EndTs,
    bool IsOpen,
    double Peak,
    DateTimeOffset PeakTs,
    int EpisodeCount,
    DateTimeOffset RaisedAtTs) : IEntity<AlertId>
{
    public int SuppressedEpisodes => CalculateSuppressedEpisodes();

    private int CalculateSuppressedEpisodes()
    {
        return EpisodeCount - 1;
    }
}