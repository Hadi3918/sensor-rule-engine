using SensorRules.Domain.Entities;
using SensorRules.Domain.Ingestion;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Tests.Ingestion;

public sealed class DeduplicatorTests
{
    private static readonly DateTimeOffset T0 = new(2025, 6, 1, 8, 0, 0, TimeSpan.Zero);

    private readonly Deduplicator _deduplicator = new();

    [Fact]
    public void First_occurrence_is_unique()
    {
        var check = _deduplicator.Register(Reading(seq: 1, value: 10, line: 1));

        check.IsDuplicate.Should().BeFalse();
        check.Original.Should().BeNull();
        _deduplicator.UniqueCount.Should().Be(1);
    }

    [Fact]
    public void Same_key_and_value_is_an_identical_duplicate()
    {
        var first = Reading(seq: 1, value: 10, line: 1);
        _deduplicator.Register(first);

        var check = _deduplicator.Register(Reading(seq: 1, value: 10, line: 9));

        check.Kind.Should().Be(DuplicateKind.Identical);
        check.Original.Should().BeSameAs(first);
        _deduplicator.UniqueCount.Should().Be(1);
    }

    [Fact]
    public void Same_key_with_different_value_is_a_conflict_and_the_first_wins()
    {
        var first = Reading(seq: 1, value: 6.274, line: 1);
        _deduplicator.Register(first);

        var check = _deduplicator.Register(Reading(seq: 1, value: 4.032, line: 2));

        check.Kind.Should().Be(DuplicateKind.Conflicting);
        check.Original.Should().BeSameAs(first, "first-wins keeps the earliest occurrence in input order");
    }

    [Fact]
    public void Same_timestamp_with_a_different_seq_is_not_a_duplicate()
    {
        _deduplicator.Register(Reading(seq: 2351, value: 4.735, line: 1));

        var check = _deduplicator.Register(Reading(seq: 2590, value: 4.9, line: 2));

        check.IsDuplicate.Should().BeFalse("the duplicate key includes seq");
        _deduplicator.UniqueCount.Should().Be(2);
    }

    [Theory]
    [InlineData("PUMP-02", "temperature", 0, 1)]
    [InlineData("PUMP-01", "pressure", 0, 1)]
    [InlineData("PUMP-01", "temperature", 10, 1)]
    public void Any_differing_key_component_makes_readings_distinct(string deviceId, string metric, int secondsOffset, long seq)
    {
        _deduplicator.Register(Reading(seq: 1, value: 1, line: 1));

        var other = new SensorReading(new ReadingKey(deviceId, metric, T0.AddSeconds(secondsOffset), seq), 1, 2);

        _deduplicator.Register(other).IsDuplicate.Should().BeFalse();
    }

    [Fact]
    public void The_same_instant_written_with_another_offset_is_a_duplicate()
    {
        _deduplicator.Register(Reading(seq: 1, value: 1, line: 1));
        var sameInstant = new SensorReading(
            new ReadingKey("PUMP-01", "temperature", T0.ToOffset(TimeSpan.FromHours(3.5)), 1), 1, 2);

        _deduplicator.Register(sameInstant).Kind.Should().Be(DuplicateKind.Identical);
    }

    private static SensorReading Reading(long seq, double value, int line) =>
        new(new ReadingKey("PUMP-01", "temperature", T0, seq), value, line);
}