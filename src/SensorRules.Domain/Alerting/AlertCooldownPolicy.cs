using SensorRules.Domain.Entities;
using SensorRules.Domain.Evaluation;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Alerting;

/// <summary>
/// Turns qualifying episodes into alerts with domain-level de-duplication: one sustained episode is one
/// alert, never one alert per offending reading, and per <c>(rule, deviceId, metric)</c> no new alert is
/// raised until the cooldown has elapsed.
/// </summary>
/// <remarks>
/// <para>The cooldown is measured in event time from the <b>end</b> of the current alert: an episode that
/// starts at most <c>cooldown</c> after it ended is merged into it (extending <c>endTs</c>, updating the peak
/// and counting the episode) instead of raising a new alert. Measuring from the end rather than the start
/// means a long episode can never be followed by a second alert straight after it ends. Episodes separated
/// by more than the cooldown produce separate alerts.</para>
/// <para>Because every merge extends the end, a series that keeps flapping with short gaps stays one alert.</para>
/// <para>The result depends only on the set of episodes, not on their order.</para>
/// </remarks>
public sealed class AlertCooldownPolicy
{
    public static readonly TimeSpan DefaultCooldown = TimeSpan.FromMinutes(5);

    public AlertCooldownPolicy(TimeSpan cooldown)
    {
        if (cooldown < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(cooldown), cooldown, "Cooldown must not be negative.");
        }

        Cooldown = cooldown;
    }

    public TimeSpan Cooldown { get; }

    public IReadOnlyList<Alert> BuildAlerts(IEnumerable<SustainedEpisode> episodes)
    {
        ArgumentNullException.ThrowIfNull(episodes);

        return episodes
            .Where(e => e.Qualifies)
            .GroupBy(e => (e.RuleId, e.Series))
            .OrderBy(g => g.Key.RuleId.Value, StringComparer.Ordinal)
            .ThenBy(g => g.Key.Series.DeviceId, StringComparer.Ordinal)
            .ThenBy(g => g.Key.Series.Metric, StringComparer.Ordinal)
            .SelectMany(g => BuildForSeries(g.OrderBy(e => e.StartTs)))
            .ToList();
    }

    private IEnumerable<Alert> BuildForSeries(IEnumerable<SustainedEpisode> orderedEpisodes)
    {
        Alert? current = null;
        foreach (var episode in orderedEpisodes)
        {
            if (current is not null && episode.StartTs - current.EndTs <= Cooldown)
            {
                current = Merge(current, episode);
                continue;
            }

            if (current is not null)
            {
                yield return current;
            }

            current = Raise(episode);
        }

        if (current is not null)
        {
            yield return current;
        }
    }

    private static Alert Raise(SustainedEpisode episode) => new(
        AlertId.From(episode.RuleId, episode.Series, episode.StartTs),
        episode.RuleId,
        episode.Series,
        episode.StartTs,
        episode.EndTs,
        episode.IsOpen,
        episode.Peak,
        episode.PeakTs,
        EpisodeCount: 1,
        RaisedAtTs: episode.StartTs + episode.RequiredDuration);

    private static Alert Merge(Alert alert, SustainedEpisode episode)
    {
        var newPeak = episode.IsMoreExtreme(episode.Peak, alert.Peak);
        return alert with
        {
            EndTs = episode.EndTs,
            IsOpen = episode.IsOpen,
            Peak = newPeak ? episode.Peak : alert.Peak,
            PeakTs = newPeak ? episode.PeakTs : alert.PeakTs,
            EpisodeCount = alert.EpisodeCount + 1,
        };
    }
}