using SensorRules.Domain.Entities;
using SensorRules.Domain.Rules;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Tests.Evaluation;

/// <summary>Builds readings of one series from (seconds after 08:00:00Z, value) pairs.</summary>
internal static class SeriesBuilder
{
    public static readonly DateTimeOffset T0 = new(2025, 6, 1, 8, 0, 0, TimeSpan.Zero);

    public static readonly SeriesKey Pump01Temperature = new("PUMP-01", "temperature");

    /// <summary>Readings in the given order; seq is the position, so ties on time resolve in listing order.</summary>
    public static List<SensorReading> Series(params (int Seconds, double Value)[] points) =>
        Series(Pump01Temperature, points);

    public static List<SensorReading> Series(SeriesKey series, params (int Seconds, double Value)[] points) =>
        points.Select((p, i) => Reading(series, p.Seconds, p.Value, seq: i + 1)).ToList();

    public static SensorReading Reading(SeriesKey series, int seconds, double value, long seq) =>
        new(new ReadingKey(series.DeviceId, series.Metric, At(seconds), seq), value, SourceLine: (int)seq);

    public static DateTimeOffset At(int seconds) => T0.AddSeconds(seconds);

    public static Rule SustainedAbove(double threshold, double durationSeconds, string id = "R-SUST", string? deviceId = "PUMP-01") =>
        new(new RuleId(id), "Overheating Sustained", true, "temperature", deviceId, "SustainedAbove",
            new RuleParameters(Threshold: threshold, DurationSeconds: durationSeconds));

    public static Rule Stateless(string operatorName, double threshold, string id, string? deviceId = null, bool enabled = true) =>
        new(new RuleId(id), "Rule " + id, enabled, "temperature", deviceId, operatorName, new RuleParameters(Threshold: threshold));

    /// <summary>Deterministic Fisher–Yates shuffle.</summary>
    public static List<T> Shuffled<T>(IEnumerable<T> items, int seed)
    {
        var list = items.ToList();
        var random = new Random(seed);
        for (var i = list.Count - 1; i > 0; i--)
        {
            var j = random.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }

        return list;
    }
}