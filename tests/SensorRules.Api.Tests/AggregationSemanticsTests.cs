using SensorRules.Api.Tests.Support;
using SensorRules.Application.Queries.GetAggregates;
using SensorRules.Application.Queries.GetAlerts;
using SensorRules.Application.Queries.GetReadings;

namespace SensorRules.Api.Tests;

/// <summary>Hand-checkable aggregation over a tiny input: acceptable-only, half-open range, empty and boundary buckets.</summary>
public sealed class AggregationSemanticsTests : IAsyncLifetime
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"sensor-rules-agg-{Guid.NewGuid():N}");
    private ApiFactory _factory = null!;

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(_directory);
        var readings = Path.Combine(_directory, "readings.jsonl");
        var rules = Path.Combine(_directory, "rules.json");

        await File.WriteAllLinesAsync(readings,
        [
            Line("08:00:00", 70, 1),
            Line("08:00:05", 72, 2),
            Line("08:00:10", 90, 3), // > 74: unacceptable, must not count
            Line("08:00:12", 71, 4),
            Line("08:00:31", 66, 5),
            Line("08:00:40", 50, 6), // exactly 'to': excluded
            Line("07:59:59", 10, 7), // before 'from': excluded
        ]);
        await File.WriteAllTextAsync(rules, """[{ "id": "R-HIGH", "name": "High", "metric": "temperature", "operator": "GreaterThan", "threshold": 74 }]""");

        _factory = new ApiFactory(readings, rules);
        (await _factory.ProcessAsync()).Succeeded.Should().BeTrue();
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public async Task Only_acceptable_readings_inside_from_to_are_aggregated_per_bucket()
    {
        var response = await _factory.GetAsync<AggregatesResponse>(
            "/api/v1/aggregates?deviceId=PUMP-01&metric=temperature&from=2025-06-01T08:00:00Z&to=2025-06-01T08:00:40Z&bucketSeconds=10");

        response.Buckets.Should().Equal(
            new BucketResponse(At("08:00:00"), 2, 71, 70, 72),
            new BucketResponse(At("08:00:10"), 1, 71, 71, 71),
            new BucketResponse(At("08:00:20"), 0, null, null, null),
            new BucketResponse(At("08:00:30"), 1, 66, 66, 66));
    }

    [Fact]
    public async Task Last_bucket_is_truncated_at_to()
    {
        var response = await _factory.GetAsync<AggregatesResponse>(
            "/api/v1/aggregates?deviceId=PUMP-01&metric=temperature&from=2025-06-01T08:00:00Z&to=2025-06-01T08:00:35Z&bucketSeconds=20");

        response.Buckets.Should().Equal(
            new BucketResponse(At("08:00:00"), 3, 71, 70, 72),
            new BucketResponse(At("08:00:20"), 1, 66, 66, 66));
    }

    private static string Line(string time, double value, long seq) =>
        $$"""{"deviceId":"PUMP-01","metric":"temperature","ts":"2025-06-01T{{time}}Z","value":{{value}},"seq":{{seq}}}""";

    private static DateTime At(string time) => DateTime.SpecifyKind(DateTime.Parse($"2025-06-01T{time}", System.Globalization.CultureInfo.InvariantCulture), DateTimeKind.Utc);
}