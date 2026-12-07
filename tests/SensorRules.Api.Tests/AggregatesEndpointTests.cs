using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using SensorRules.Api.Tests.Support;
using SensorRules.Application.Abstractions.External;
using SensorRules.Application.Queries.GetAggregates;
using SensorRules.Application.Queries.GetAlerts;
using SensorRules.Application.Queries.GetReadings;
using SensorRules.Domain.Entities;
using SensorRules.Domain.Repositories;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Api.Tests;

[Collection(SuppliedDataCollection.Name)]
public sealed class AggregatesEndpointTests(SuppliedDataApi api)
{
    private const string Day = "from=2025-06-01T00:00:00Z&to=2025-06-02T00:00:00Z";

    [Fact]
    public async Task Five_minute_buckets_match_an_independent_calculation()
    {
        var response = await api.Factory.GetAsync<AggregatesResponse>(
            "/api/v1/aggregates?deviceId=PUMP-01&metric=temperature&from=2025-06-01T08:00:00Z&to=2025-06-01T08:36:00Z&bucketSeconds=300");

        // Expected values from an independent Python re-implementation of ingestion, rules and bucketing.
        (int Count, double? Avg, double? Min, double? Max)[] expected =
        [
            (30, 68.8275, 67.808, 70.112),
            (30, 68.52343333333333, 67.508, 69.825),
            (30, 68.2167, 67.654, 68.81),
            (30, 68.09656666666669, 67.285, 68.739),
            (30, 68.58716666666668, 68.025, 69.088),
            (29, 67.58910344827585, 66.862, 68.704),
            (28, 67.46210714285715, 66.811, 68.474),
            (0, null, null, null),
        ];

        response.BucketSeconds.Should().Be(300);
        response.Buckets.Should().HaveCount(8, "36 minutes in 5-minute buckets: the last bucket is truncated at 'to'");
        response.Buckets.Select(b => b.BucketStart).Should().Equal(Enumerable.Range(0, 8).Select(k => new DateTime(2025, 6, 1, 8, 5 * k, 0, DateTimeKind.Utc)));
        for (var k = 0; k < expected.Length; k++)
        {
            var bucket = response.Buckets[k];
            bucket.Count.Should().Be(expected[k].Count);
            bucket.Min.Should().Be(expected[k].Min);
            bucket.Max.Should().Be(expected[k].Max);
            if (expected[k].Avg is { } avg)
            {
                bucket.Avg.Should().BeApproximately(avg, 1e-9);
            }
            else
            {
                bucket.Avg.Should().BeNull();
            }
        }
    }

    [Fact]
    public async Task Unacceptable_readings_are_not_aggregated()
    {
        // PUMP-02 pressure stays above 9.5 from 08:18:30 to 08:30:50: every reading in 08:20-08:30 is unacceptable.
        const string window = "deviceId=PUMP-02&metric=pressure&from=2025-06-01T08:20:00Z&to=2025-06-01T08:30:00Z";
        var stored = await api.Factory.GetAsync<ReadingsResponse>($"/api/v1/readings?{window}&limit=1000");
        stored.Readings.Should().NotBeEmpty().And.OnlyContain(r => r.Status == "unacceptable");

        var aggregates = await api.Factory.GetAsync<AggregatesResponse>($"/api/v1/aggregates?{window}&bucketSeconds=300");

        aggregates.Buckets.Should().HaveCount(2).And.OnlyContain(b => b.Count == 0 && b.Avg == null && b.Min == null && b.Max == null);
    }

    [Fact]
    public async Task Bucket_counts_over_all_series_add_up_to_the_acceptable_readings()
    {
        IReadOnlyList<Domain.ValueObjects.SeriesKey> series;
        await using (var scope = api.Factory.Services.CreateAsyncScope())
        {
            series = await scope.ServiceProvider.GetRequiredService<IReadingRepository>().GetSeriesKeysAsync();
        }

        var total = 0;
        foreach (var s in series)
        {
            var response = await api.Factory.GetAsync<AggregatesResponse>($"/api/v1/aggregates?deviceId={s.DeviceId}&metric={s.Metric}&{Day}&bucket=1h");
            total += response.Buckets.Sum(b => b.Count);
        }

        series.Should().HaveCount(10);
        total.Should().Be(1904);
    }

    [Fact]
    public async Task Unknown_series_returns_empty_buckets_not_404()
    {
        var response = await api.Factory.GetAsync<AggregatesResponse>(
            "/api/v1/aggregates?deviceId=NOPE-99&metric=temperature&from=2025-06-01T08:00:00Z&to=2025-06-01T08:30:00Z&bucket=10m");

        response.BucketSeconds.Should().Be(600);
        response.Buckets.Should().HaveCount(3).And.OnlyContain(b => b.Count == 0 && b.Avg == null);
    }

    [Theory]
    [InlineData("bucket=5m")]
    [InlineData("bucket=300s")]
    [InlineData("bucket=300")]
    public async Task Bucket_accepts_a_duration_with_unit(string bucket)
    {
        const string query = "deviceId=PUMP-01&metric=temperature&from=2025-06-01T08:00:00Z&to=2025-06-01T08:30:00Z";
        var expected = await api.Factory.GetAsync<AggregatesResponse>($"/api/v1/aggregates?{query}&bucketSeconds=300");

        var actual = await api.Factory.GetAsync<AggregatesResponse>($"/api/v1/aggregates?{query}&{bucket}");

        actual.Should().BeEquivalentTo(expected);
    }

    [Theory]
    [InlineData("metric=temperature&from=2025-06-01T08:00:00Z&to=2025-06-01T09:00:00Z&bucketSeconds=60", "deviceId")]
    [InlineData("deviceId=PUMP-01&from=2025-06-01T08:00:00Z&to=2025-06-01T09:00:00Z&bucketSeconds=60", "metric")]
    [InlineData("deviceId=PUMP-01&metric=temperature&to=2025-06-01T09:00:00Z&bucketSeconds=60", "from")]
    [InlineData("deviceId=PUMP-01&metric=temperature&from=2025-06-01T08:00:00Z&bucketSeconds=60", "to")]
    [InlineData("deviceId=PUMP-01&metric=temperature&from=2025-06-01T08:00:00Z&to=2025-06-01T09:00:00Z", "bucketSeconds")]
    [InlineData("deviceId=PUMP-01&metric=temperature&from=2025-06-01T08:00:00&to=2025-06-01T09:00:00Z&bucketSeconds=60", "from")]
    [InlineData("deviceId=PUMP-01&metric=temperature&from=2025-06-01T08:00:00%2B03:30&to=2025-06-01T09:00:00Z&bucketSeconds=60", "from")]
    [InlineData("deviceId=PUMP-01&metric=temperature&from=yesterday&to=2025-06-01T09:00:00Z&bucketSeconds=60", "from")]
    [InlineData("deviceId=PUMP-01&metric=temperature&from=2025-06-01T09:00:00Z&to=2025-06-01T09:00:00Z&bucketSeconds=60", "to")]
    [InlineData("deviceId=PUMP-01&metric=temperature&from=2025-06-01T10:00:00Z&to=2025-06-01T09:00:00Z&bucketSeconds=60", "to")]
    [InlineData("deviceId=PUMP-01&metric=temperature&from=2025-06-01T08:00:00Z&to=2025-06-01T09:00:00Z&bucketSeconds=0", "bucketSeconds")]
    [InlineData("deviceId=PUMP-01&metric=temperature&from=2025-06-01T08:00:00Z&to=2025-06-01T09:00:00Z&bucketSeconds=-60", "bucketSeconds")]
    [InlineData("deviceId=PUMP-01&metric=temperature&from=2025-06-01T08:00:00Z&to=2025-06-01T09:00:00Z&bucketSeconds=1.5", "bucketSeconds")]
    [InlineData("deviceId=PUMP-01&metric=temperature&from=2025-06-01T08:00:00Z&to=2025-06-01T09:00:00Z&bucket=5x", "bucket")]
    [InlineData("deviceId=PUMP-01&metric=temperature&from=2025-06-01T08:00:00Z&to=2025-06-01T09:00:00Z&bucket=5m&bucketSeconds=300", "bucket")]
    [InlineData("deviceId=PUMP-01&metric=temperature&from=2025-06-01T00:00:00Z&to=2025-06-02T00:00:00Z&bucketSeconds=1", "bucketSeconds")]
    public async Task Invalid_requests_return_400_problem_details_naming_the_parameter(string query, string parameter)
    {
        using var client = api.Factory.CreateClient();

        using var response = await client.GetAsync(new Uri($"/api/v1/aggregates?{query}", UriKind.Relative));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(ApiFactory.Json);
        problem!.Errors.Should().ContainKey(parameter);
    }

    [Fact]
    public async Task Every_problem_is_reported_at_once()
    {
        using var client = api.Factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/api/v1/aggregates?from=bad&bucketSeconds=0", UriKind.Relative));

        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(ApiFactory.Json);
        problem!.Errors.Keys.Should().BeEquivalentTo("deviceId", "metric", "from", "to", "bucketSeconds");
    }

    [Fact]
    public async Task Offset_plus_zero_survives_query_string_decoding()
    {
        // An unencoded '+' decodes to a space; "+00:00" must still be accepted as UTC.
        var response = await api.Factory.GetAsync<AggregatesResponse>(
            "/api/v1/aggregates?deviceId=PUMP-01&metric=temperature&from=2025-06-01T08:00:00+00:00&to=2025-06-01T08:05:00Z&bucketSeconds=300");

        response.Buckets.Should().ContainSingle().Which.Count.Should().Be(30);
    }
}