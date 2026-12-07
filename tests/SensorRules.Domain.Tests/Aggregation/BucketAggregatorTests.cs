using SensorRules.Domain.Aggregation;
using SensorRules.Domain.Entities;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Tests.Aggregation;

public sealed class BucketAggregatorTests
{
    private static readonly DateTimeOffset T0 = new(2025, 6, 1, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Buckets_are_aligned_to_from_and_computed_per_bucket()
    {
        var window = AggregationWindow.Create(T0, T0.AddMinutes(10), TimeSpan.FromMinutes(5));

        var buckets = BucketAggregator.Aggregate([At(0, 10), At(60, 20), At(299, 30), At(300, 7), At(599, 9)], window);

        buckets.Should().Equal(
            new BucketAggregate(T0, 3, 20, 10, 30),
            new BucketAggregate(T0.AddMinutes(5), 2, 8, 7, 9));
    }

    [Fact]
    public void Range_is_half_open_from_included_to_excluded()
    {
        var window = AggregationWindow.Create(T0, T0.AddSeconds(60), TimeSpan.FromSeconds(60));

        var buckets = BucketAggregator.Aggregate([At(-1, 100), At(0, 1), At(59, 2), At(60, 100)], window);

        buckets.Should().ContainSingle().Which.Should().Be(new BucketAggregate(T0, 2, 1.5, 1, 2));
    }

    [Fact]
    public void A_value_on_a_bucket_boundary_belongs_to_the_later_bucket()
    {
        var window = AggregationWindow.Create(T0, T0.AddSeconds(20), TimeSpan.FromSeconds(10));

        var buckets = BucketAggregator.Aggregate([At(10, 5)], window);

        buckets.Select(b => b.Count).Should().Equal(0, 1);
    }

    [Fact]
    public void Empty_buckets_are_returned_with_count_zero_and_no_statistics()
    {
        var window = AggregationWindow.Create(T0, T0.AddSeconds(30), TimeSpan.FromSeconds(10));

        var buckets = BucketAggregator.Aggregate([At(25, 4)], window);

        buckets.Should().HaveCount(3);
        buckets[0].Should().Be(new BucketAggregate(T0, 0, null, null, null));
        buckets[1].Should().Be(new BucketAggregate(T0.AddSeconds(10), 0, null, null, null));
        buckets[2].Count.Should().Be(1);
    }

    [Fact]
    public void Last_bucket_is_truncated_at_to()
    {
        var window = AggregationWindow.Create(T0, T0.AddSeconds(25), TimeSpan.FromSeconds(10));

        var buckets = BucketAggregator.Aggregate([At(21, 1), At(24, 3), At(26, 100)], window);

        window.BucketCount.Should().Be(3);
        buckets.Select(b => b.BucketStart).Should().Equal(T0, T0.AddSeconds(10), T0.AddSeconds(20));
        buckets[2].Should().Be(new BucketAggregate(T0.AddSeconds(20), 2, 2, 1, 3), "t=26 is past 'to' even though it is inside the nominal bucket");
    }

    [Fact]
    public void Input_order_does_not_matter()
    {
        var window = AggregationWindow.Create(T0, T0.AddMinutes(2), TimeSpan.FromMinutes(1));
        TimedValue[] values = [At(5, 3), At(70, -1), At(1, 8), At(119, 2), At(30, 4)];

        BucketAggregator.Aggregate(values.Reverse(), window).Should().Equal(BucketAggregator.Aggregate(values, window));
    }

    [Fact]
    public void Negative_values_give_correct_min_and_max()
    {
        var window = AggregationWindow.Create(T0, T0.AddSeconds(10), TimeSpan.FromSeconds(10));

        BucketAggregator.Aggregate([At(1, -3), At(2, -7)], window)
            .Should().ContainSingle().Which.Should().Be(new BucketAggregate(T0, 2, -5, -7, -3));
    }

    private static TimedValue At(int seconds, double value) => new(T0.AddSeconds(seconds), value);
}