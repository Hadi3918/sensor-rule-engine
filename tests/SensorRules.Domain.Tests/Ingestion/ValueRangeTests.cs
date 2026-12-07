using SensorRules.Domain.Entities;
using SensorRules.Domain.Ingestion;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Tests.Ingestion;

public sealed class ValueRangeTests
{
    [Fact]
    public void Range_with_min_above_max_is_rejected()
    {
        var act = () => new ValueRange(10, 1);

        act.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(10, true)]
    [InlineData(-0.001, false)]
    [InlineData(10.001, false)]
    public void Bounds_are_inclusive(double value, bool expected)
    {
        new ValueRange(0, 10).Contains(value).Should().Be(expected);
    }
}