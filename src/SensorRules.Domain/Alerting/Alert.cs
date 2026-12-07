using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using SensorRules.Domain.Readings;
using SensorRules.Domain.Rules;

namespace SensorRules.Domain.Alerting;

/// <summary>
/// Deterministic alert identity derived from <c>(ruleId, deviceId, metric, startTs)</c> of the alert's
/// first episode. Re-processing the same data yields the same id, which is what makes alert storage
/// idempotent; later episodes merged into the alert never change it.
/// </summary>
public readonly record struct AlertId(string Value)
{
    public static AlertId From(RuleId ruleId, SeriesKey series, DateTimeOffset startTs)
    {
        var canonical = string.Join(
            '|',
            ruleId.Value,
            series.DeviceId,
            series.Metric,
            startTs.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture));

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return new AlertId(Convert.ToHexString(hash, 0, 16).ToLowerInvariant());
    }

    public override string ToString() => Value;
}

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
    DateTimeOffset RaisedAtTs)
{
    public int SuppressedEpisodes => EpisodeCount - 1;
}
