using SensorRules.Domain.Entities;
using SensorRules.Domain.Ingestion;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Tests.Ingestion;

/// <summary>Builders for raw candidates; tests change only the field under test via <c>with</c>.</summary>
internal static class Candidates
{
    public static ReadingCandidate Valid(int line = 1) => new(
        line,
        RawField.OfString("PUMP-01"),
        RawField.OfString("temperature"),
        RawField.OfString("2025-06-01T08:33:00Z"),
        RawField.OfNumber("67.21"),
        RawField.OfNumber("1199"));

    /// <summary>The physical limits used in configuration (appsettings) for the supplied data.</summary>
    public static MetricLimits DefaultLimits { get; } = new(new Dictionary<string, ValueRange>
    {
        ["temperature"] = new(-50, 200),
        ["pressure"] = new(0, 100),
        ["vibration"] = new(-50, 50),
    });
}