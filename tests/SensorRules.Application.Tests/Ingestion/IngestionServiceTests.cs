using Microsoft.Extensions.Logging.Abstractions;
using SensorRules.Application.Services.Ingestion;
using SensorRules.Domain.Entities;
using SensorRules.Domain.Ingestion;
using SensorRules.Domain.ValueObjects;
using static SensorRules.Application.Tests.Ingestion.InMemoryReadingSource;

namespace SensorRules.Application.Tests.Ingestion;

public sealed class IngestionServiceTests
{
    private static readonly MetricLimits Limits = new(new Dictionary<string, ValueRange>
    {
        ["temperature"] = new(-50, 200),
        ["pressure"] = new(0, 100),
        ["vibration"] = new(-50, 50),
    });

    private readonly IngestionService _pipeline = new(new ReadingValidator(Limits), NullLogger<IngestionService>.Instance);

    [Fact]
    public async Task Separates_accepted_rejected_and_duplicate_records()
    {
        var source = new InMemoryReadingSource(
            Line("PUMP-01", "temperature", "2025-06-01T08:00:00Z", 70.0, 1),
            Line("PUMP-01", "temperature", "2025-06-01T08:00:10Z", 71.0, 2),
            Line("PUMP-01", "temperature", "2025-06-01T08:00:00Z", 70.0, 1), // identical duplicate
            Line("PUMP-01", "temperature", "2025-06-01T08:00:10Z", 99.0, 2), // conflicting duplicate
            """{"deviceId": "PUMP-01", "metric": "temperature", "ts": "2025-06-01""", // truncated
            Line("PUMP-01", "temperature", "2025-06-31T08:00:00Z", 70.0, 3), // impossible date
            "",
            Line("FAN-03", "vibration", "2025-06-01T08:00:00Z", -9999, 4)); // sentinel

        var result = await _pipeline.RunAsync(source);

        result.Readings.Select(r => r.Seq).Should().Equal(1, 2);
        result.Readings[1].Value.Should().Be(71.0, "first-wins keeps the first value of a conflicting duplicate");

        var stats = result.Statistics;
        stats.TotalLines.Should().Be(8);
        stats.BlankLines.Should().Be(1);
        stats.ParsedRecords.Should().Be(6);
        stats.MalformedRecords.Should().Be(1);
        stats.InvalidRecords.Should().Be(2);
        stats.TotalRejected.Should().Be(3);
        stats.DuplicatesRemoved.Should().Be(2);
        stats.ConflictingDuplicates.Should().Be(1);
        stats.AcceptedReadings.Should().Be(2);

        result.Rejections.Select(r => (r.LineNumber, r.Reason)).Should().Equal(
            (5, RejectionReason.MalformedRecord),
            (6, RejectionReason.InvalidTimestamp),
            (8, RejectionReason.OutOfPhysicalRange));

        result.Duplicates.Select(d => (d.Dropped.SourceLine, d.Kept.SourceLine, d.Kind)).Should().Equal(
            (3, 1, DuplicateKind.Identical),
            (4, 2, DuplicateKind.Conflicting));
    }

    [Fact]
    public async Task Invalid_records_never_count_as_duplicates()
    {
        var bad = Line("PUMP-01", "temperature", "2025-06-01T08:00:00Z", 1_000_000, 1);

        var result = await _pipeline.RunAsync(new InMemoryReadingSource(bad, bad));

        result.Statistics.InvalidRecords.Should().Be(2);
        result.Statistics.DuplicatesRemoved.Should().Be(0);
    }

    [Fact]
    public async Task Empty_source_produces_zero_counts()
    {
        var result = await _pipeline.RunAsync(new InMemoryReadingSource());

        result.Readings.Should().BeEmpty();
        result.Statistics.TotalLines.Should().Be(0);
        result.Statistics.TotalRejected.Should().Be(0);
    }
}