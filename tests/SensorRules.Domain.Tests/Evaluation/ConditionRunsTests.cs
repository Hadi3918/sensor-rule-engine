using SensorRules.Domain.Entities;
using SensorRules.Domain.Evaluation;
using SensorRules.Domain.ValueObjects;
using static SensorRules.Domain.Tests.Evaluation.SeriesBuilder;

namespace SensorRules.Domain.Tests.Evaluation;

public sealed class ConditionRunsTests
{
    private static readonly Func<double, bool> Above80 = v => v > 80;

    [Fact]
    public void Finds_closed_and_open_runs()
    {
        var series = Series((0, 70), (10, 81), (20, 82), (30, 70), (40, 85), (50, 86));

        ConditionRuns.Find(series, Above80).Should().Equal(
            new ConditionRun(1, 2, 3),
            new ConditionRun(4, 5, null));
    }

    [Fact]
    public void Time_gap_does_not_end_a_run()
    {
        var series = Series((0, 81), (300, 82), (310, 70));

        ConditionRuns.Find(series, Above80).Should().Equal(new ConditionRun(0, 1, 2));
    }

    [Fact]
    public void No_run_when_the_condition_never_holds()
    {
        ConditionRuns.Find(Series((0, 1), (10, 2)), Above80).Should().BeEmpty();
        ConditionRuns.Find(Series(), Above80).Should().BeEmpty();
    }

    [Fact]
    public void Unordered_series_is_rejected()
    {
        var series = Series((10, 81), (0, 82));

        var act = () => ConditionRuns.Find(series, Above80);

        act.Should().Throw<ArgumentException>().WithMessage("*ordered*");
    }

    [Fact]
    public void Series_mixing_devices_is_rejected()
    {
        var series = new List<SensorReading>
        {
            Reading(Pump01Temperature, 0, 81, 1),
            Reading(new SeriesKey("PUMP-02", "temperature"), 10, 81, 2),
        };

        var act = () => ConditionRuns.Find(series, Above80);

        act.Should().Throw<ArgumentException>().WithMessage("*mixes*");
    }

    [Fact]
    public void Ties_on_time_are_ordered_by_seq()
    {
        var later = Reading(Pump01Temperature, 10, 70, seq: 2);
        var earlier = Reading(Pump01Temperature, 10, 85, seq: 1);

        SeriesOrder.Sort([later, earlier]).Should().Equal(earlier, later);
    }
}