using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Entities;

/// <summary>A validated sensor reading. Instances only exist for records that passed validation.</summary>
/// <param name="Key">Natural identity of the reading: <c>(deviceId, metric, ts, seq)</c>.</param>
/// <param name="Value">Finite measured value.</param>
/// <param name="SourceLine">1-based line number in the input it came from (diagnostics only, not identity).</param>
public sealed record SensorReading(ReadingKey Key, double Value, int SourceLine) : IEntity<ReadingKey>
{
    public ReadingKey Id => Key;

    public string DeviceId => Key.DeviceId;

    public string Metric => Key.Metric;

    public DateTimeOffset Timestamp => Key.Timestamp;

    public long Seq => Key.Seq;

    public SeriesKey Series => Key.Series;
}