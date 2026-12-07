using SensorRules.Domain.Entities;
using SensorRules.Domain.Evaluation;
using SensorRules.Domain.Rules;
using SensorRules.Domain.Rules.Operators;
using SensorRules.Domain.ValueObjects;
using static SensorRules.Domain.Tests.Evaluation.SeriesBuilder;

namespace SensorRules.Domain.Tests.Evaluation;

public sealed class SustainedAboveOperatorTests
{
    private readonly SustainedAboveOperator _operator = new();
    private readonly Rule _rule = SustainedAbove(threshold: 80, durationSeconds: 30);

    [Fact]
    public void Episode_lasting_exactly_the_duration_qualifies()
    {
        // 10 s sampling: four consecutive readings above 80 span 30 s.
        var series = Series((0, 75), (10, 81), (20, 83), (30, 82), (40, 81), (50, 79));

        var result = _operator.Evaluate(_rule, series);

        var episode = result.Episodes.Should().ContainSingle().Subject;
        episode.StartTs.Should().Be(At(10), "the episode starts at the first reading above the threshold");
        episode.LastViolatingTs.Should().Be(At(40));
        episode.EndTs.Should().Be(At(50), "the episode ends at the reading that drops back to or below the threshold");
        episode.IsOpen.Should().BeFalse();
        episode.Duration.Should().Be(TimeSpan.FromSeconds(30));
        episode.Qualifies.Should().BeTrue();
        episode.ReadingCount.Should().Be(4);
        episode.RuleId.Should().Be(_rule.Id);
        episode.Series.Should().Be(Pump01Temperature);

        result.Violations.Keys.Should().BeEquivalentTo(series.Skip(1).Take(4).Select(r => r.Key));
    }

    [Fact]
    public void Shorter_episode_is_reported_but_violates_nothing()
    {
        var series = Series((0, 81), (10, 82), (20, 83), (30, 70));

        var result = _operator.Evaluate(_rule, series);

        var episode = result.Episodes.Should().ContainSingle().Subject;
        episode.Duration.Should().Be(TimeSpan.FromSeconds(20));
        episode.Qualifies.Should().BeFalse();
        result.Violations.Should().BeEmpty();
    }

    [Fact]
    public void Value_equal_to_the_threshold_is_not_above_it()
    {
        var series = Series((0, 81), (10, 80), (20, 81), (30, 81), (40, 81));

        var result = _operator.Evaluate(_rule, series);

        result.Episodes.Should().HaveCount(2, "80 is not above 80 and therefore ends the first episode");
        result.Episodes[0].EndTs.Should().Be(At(10));
        result.Violations.Should().BeEmpty("neither episode lasts 30 s");
    }

    [Fact]
    public void Episode_still_running_at_the_end_of_the_data_is_open()
    {
        var series = Series((0, 70), (10, 85), (20, 86), (30, 87), (40, 88));

        var episode = _operator.Evaluate(_rule, series).Episodes.Single();

        episode.IsOpen.Should().BeTrue();
        episode.EndTs.Should().Be(At(40), "an open episode ends at the last observed reading");
        episode.Qualifies.Should().BeTrue();
    }

    [Fact]
    public void Missing_readings_do_not_interrupt_an_episode()
    {
        var series = Series((0, 81), (60, 82), (70, 70));

        var episode = _operator.Evaluate(_rule, series).Episodes.Single();

        episode.Duration.Should().Be(TimeSpan.FromSeconds(60));
        episode.Qualifies.Should().BeTrue();
    }

    [Fact]
    public void Peak_is_the_highest_value_and_its_first_timestamp()
    {
        var series = Series((0, 81), (10, 95), (20, 90), (30, 95), (40, 70));

        var episode = _operator.Evaluate(_rule, series).Episodes.Single();

        episode.Peak.Should().Be(95);
        episode.PeakTs.Should().Be(At(10));
    }

    [Fact]
    public void Each_episode_is_judged_on_its_own()
    {
        var series = Series(
            (0, 81), (10, 81), (20, 81), (30, 81), // 30 s: qualifies
            (40, 70),
            (50, 81), (60, 81), // 10 s: does not
            (70, 70),
            (80, 90), (90, 90), (100, 90), (110, 90), (120, 90)); // 40 s, open: qualifies

        var result = _operator.Evaluate(_rule, series);

        result.Episodes.Select(e => (e.StartTs, e.Qualifies, e.IsOpen)).Should().Equal(
            (At(0), true, false),
            (At(50), false, false),
            (At(80), true, true));
        result.Violations.Should().HaveCount(4 + 5);
    }

    [Fact]
    public void Readings_sharing_a_timestamp_are_ordered_by_seq()
    {
        // At t=10 two readings exist; the one with the lower seq (70) comes first and ends the episode.
        var series = new[]
        {
            Reading(Pump01Temperature, 0, 85, seq: 1),
            Reading(Pump01Temperature, 10, 70, seq: 2),
            Reading(Pump01Temperature, 10, 85, seq: 3),
            Reading(Pump01Temperature, 20, 85, seq: 4),
        };

        var result = _operator.Evaluate(_rule, series);

        result.Episodes.Select(e => e.StartTs).Should().Equal(At(0), At(10));
    }

    [Fact]
    public void Violation_reason_explains_the_episode()
    {
        var series = Series((0, 81), (10, 84.5), (20, 82), (30, 81), (40, 70));

        var reason = _operator.Evaluate(_rule, series).Violations.Values.First();

        reason.Should().Be(
            "temperature stayed above 80 for 30s (2025-06-01T08:00:00Z to 2025-06-01T08:00:30Z, peak 84.5), "
            + "reaching the 30s limit of 'Overheating Sustained'");
    }

    [Fact]
    public void Empty_series_yields_nothing()
    {
        _operator.Evaluate(_rule, []).Should().BeSameAs(SeriesEvaluation.Empty);
    }

    [Fact]
    public void Unordered_series_is_rejected_rather_than_misjudged()
    {
        var act = () => _operator.Evaluate(_rule, Series((10, 81), (0, 81)));

        act.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(null, 30.0, "threshold")]
    [InlineData(80.0, null, "durationSeconds")]
    [InlineData(80.0, 0.0, "greater than zero")]
    [InlineData(80.0, -5.0, "greater than zero")]
    public void Definition_needs_a_threshold_and_a_positive_duration(double? threshold, double? duration, string expected)
    {
        var errors = _operator.ValidateDefinition(new RuleParameters(Threshold: threshold, DurationSeconds: duration));

        errors.Should().ContainSingle().Which.Should().Contain(expected);
    }

    [Fact]
    public void Condition_is_described()
    {
        _operator.DescribeCondition(_rule.Parameters).Should().Be("value > 80 for at least 30s");
    }
}