using Microsoft.Extensions.Logging.Abstractions;
using SensorRules.Application.Ingestion;
using SensorRules.Domain.Ingestion;
using SensorRules.Infrastructure.Ingestion;

namespace SensorRules.Application.Tests.Ingestion;

/// <summary>
/// Locks the ingestion counts for the supplied <c>data/readings.jsonl</c>. The expected numbers were
/// established by an independent profile of the file (docs/PRD.md §3), not by running this code.
/// </summary>
public sealed class SuppliedReadingsIngestionTests
{
    private static readonly MetricLimits Limits = new(new Dictionary<string, ValueRange>
    {
        ["temperature"] = new(-50, 200),
        ["pressure"] = new(0, 100),
        ["vibration"] = new(-50, 50),
    });

    [Fact]
    public async Task Counts_match_the_profiled_input()
    {
        var pipeline = new IngestionPipeline(new ReadingValidator(Limits), NullLogger<IngestionPipeline>.Instance);

        var result = await pipeline.RunAsync(new JsonlFileReadingSource(TestData.ReadingsPath));
        var stats = result.Statistics;

        stats.TotalLines.Should().Be(2150);
        stats.BlankLines.Should().Be(0);
        stats.MalformedRecords.Should().Be(1);
        stats.ParsedRecords.Should().Be(2149);
        stats.RejectionsByReason.Should().BeEquivalentTo(new Dictionary<RejectionReason, int>
        {
            [RejectionReason.MalformedRecord] = 1,
            [RejectionReason.MissingField] = 4, // value, metric, deviceId, seq
            [RejectionReason.EmptyDeviceId] = 1,
            [RejectionReason.InvalidFieldType] = 1, // "value": "NaN"
            [RejectionReason.InvalidTimestamp] = 1, // 2025-06-31
            [RejectionReason.NonUtcTimestamp] = 1, // no 'Z'
            [RejectionReason.OutOfPhysicalRange] = 3, // 1e6 °, -9999 vibration, -3.2 pressure
        });
        stats.InvalidRecords.Should().Be(11);
        stats.DuplicatesRemoved.Should().Be(38);
        stats.ConflictingDuplicates.Should().Be(8);
        stats.AcceptedReadings.Should().Be(2100);
        result.Readings.Should().HaveCount(2100);
    }

    [Fact]
    public async Task Line_accounting_invariants_hold()
    {
        var pipeline = new IngestionPipeline(new ReadingValidator(Limits), NullLogger<IngestionPipeline>.Instance);

        var stats = (await pipeline.RunAsync(new JsonlFileReadingSource(TestData.ReadingsPath))).Statistics;

        (stats.BlankLines + stats.MalformedRecords + stats.ParsedRecords).Should().Be(stats.TotalLines);
        (stats.InvalidRecords + stats.DuplicatesRemoved + stats.AcceptedReadings).Should().Be(stats.ParsedRecords);
    }
}
