using System.Globalization;
using SensorRules.Domain.Entities;

namespace SensorRules.Domain.ValueObjects;

/// <summary>Identifies one time series: a metric reported by a device.</summary>
public readonly record struct SeriesKey(string DeviceId, string Metric)
{
    public override string ToString() => $"{DeviceId}/{Metric}";
}

/// <summary>
/// Natural identity of a reading: <c>(deviceId, metric, ts, seq)</c>.
/// Two readings with an equal key are duplicates of each other (task §4).
/// </summary>
/// <remarks>
/// <see cref="Timestamp"/> is always normalized to UTC (offset zero) by validation;
/// <see cref="DateTimeOffset"/> equality compares instants, so equality is offset-independent anyway.
/// </remarks>
public readonly record struct ReadingKey(string DeviceId, string Metric, DateTimeOffset Timestamp, long Seq)
{
    public SeriesKey Series => GetSeries();

    private SeriesKey GetSeries()
    {
        return new(DeviceId, Metric);
    }

    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{DeviceId}/{Metric}@{Timestamp:yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'}#{Seq}");
}