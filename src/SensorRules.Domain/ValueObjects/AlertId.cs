using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using SensorRules.Domain.Entities;

namespace SensorRules.Domain.ValueObjects;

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