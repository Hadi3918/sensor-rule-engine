using SensorRules.Domain.Aggregation;
using SensorRules.Domain.Entities;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Tests.Aggregation;

public sealed class AggregationWindowTests
{
    private static readonly DateTimeOffset T0 = new(2025, 6, 1, 8, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(600, 300, 2)]
    [InlineData(601, 300, 3)]
    [InlineData(1, 300, 1)]
    [InlineData(300, 1, 300)]
    public void Bucket_count_rounds_up(int rangeSeconds, int bucketSeconds, int expected) =>
        AggregationWindow.Create(T0, T0.AddSeconds(rangeSeconds), TimeSpan.FromSeconds(bucketSeconds)).BucketCount.Should().Be(expected);

    [Fact]
    public void To_must_be_after_from()
    {
        AggregationWindow.Validate(T0, T0, TimeSpan.FromSeconds(1)).Should().ContainSingle().Which.Parameter.Should().Be("to");
        AggregationWindow.Validate(T0, T0.AddSeconds(-1), TimeSpan.FromSeconds(1)).Should().ContainSingle();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Bucket_must_be_positive(int bucketSeconds) =>
        AggregationWindow.Validate(T0, T0.AddHours(1), TimeSpan.FromSeconds(bucketSeconds))
            .Should().ContainSingle().Which.Parameter.Should().Be("bucket");

    [Fact]
    public void Bucket_count_is_capped()
    {
        AggregationWindow.Validate(T0, T0.AddSeconds(AggregationWindow.MaxBuckets), TimeSpan.FromSeconds(1)).Should().BeEmpty();

        AggregationWindow.Validate(T0, T0.AddSeconds(AggregationWindow.MaxBuckets + 1), TimeSpan.FromSeconds(1))
            .Should().ContainSingle().Which.Message.Should().Contain("10001 buckets");
    }

    [Fact]
    public void Create_rejects_invalid_parameters() =>
        FluentActions.Invoking(() => AggregationWindow.Create(T0, T0, TimeSpan.FromSeconds(1))).Should().Throw<ArgumentException>();

    [Fact]
    public void Bucket_of_maps_timestamps_to_buckets()
    {
        var window = AggregationWindow.Create(T0, T0.AddSeconds(25), TimeSpan.FromSeconds(10));

        window.BucketOf(T0).Should().Be(0);
        window.BucketOf(T0.AddTicks(-1)).Should().BeNull();
        window.BucketOf(T0.AddSeconds(19.9999999)).Should().Be(1);
        window.BucketOf(T0.AddSeconds(24)).Should().Be(2);
        window.BucketOf(T0.AddSeconds(25)).Should().BeNull();
    }
}