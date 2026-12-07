using SensorRules.Domain.Alerting;
using SensorRules.Domain.Entities;
using SensorRules.Domain.Evaluation;
using SensorRules.Domain.Rules;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Tests.Alerting;

public sealed class AlertCooldownPolicyTests
{
    private static readonly DateTimeOffset T0 = new(2025, 6, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly RuleId RuleA = new("R-A");
    private static readonly SeriesKey Pump01 = new("PUMP-01", "temperature");

    private readonly AlertCooldownPolicy _policy = new(AlertCooldownPolicy.DefaultCooldown);

    [Fact]
    public void Default_cooldown_is_five_minutes()
    {
        AlertCooldownPolicy.DefaultCooldown.Should().Be(TimeSpan.FromMinutes(5));
    }

    [Fact]
    public void Qualifying_episode_raises_one_alert()
    {
        var episode = Episode(start: 10, last: 60, end: 70, peak: 91, peakAt: 30);

        var alert = _policy.BuildAlerts([episode]).Should().ContainSingle().Subject;

        alert.Should().Be(new Alert(
            AlertId.From(RuleA, Pump01, At(10)),
            RuleA,
            Pump01,
            StartTs: At(10),
            EndTs: At(70),
            IsOpen: false,
            Peak: 91,
            PeakTs: At(30),
            EpisodeCount: 1,
            RaisedAtTs: At(40)));
    }

    [Fact]
    public void Episode_too_short_to_qualify_raises_nothing()
    {
        _policy.BuildAlerts([Episode(start: 0, last: 20, end: 30)]).Should().BeEmpty();
    }

    [Theory]
    [InlineData(60)]
    [InlineData(299)]
    [InlineData(300)] // exactly the cooldown still counts as within it
    public void Episode_starting_within_the_cooldown_is_merged(int gapSeconds)
    {
        var first = Episode(start: 0, last: 50, end: 60, peak: 85, peakAt: 20);
        var second = Episode(start: 60 + gapSeconds, last: 60 + gapSeconds + 40, end: 60 + gapSeconds + 50, peak: 95, peakAt: 60 + gapSeconds + 10);

        var alert = _policy.BuildAlerts([first, second]).Should().ContainSingle().Subject;

        alert.Id.Should().Be(AlertId.From(RuleA, Pump01, At(0)), "the id comes from the first episode and never changes");
        alert.StartTs.Should().Be(At(0));
        alert.EndTs.Should().Be(At(60 + gapSeconds + 50));
        alert.Peak.Should().Be(95);
        alert.PeakTs.Should().Be(At(60 + gapSeconds + 10));
        alert.EpisodeCount.Should().Be(2);
        alert.SuppressedEpisodes.Should().Be(1);
    }

    [Theory]
    [InlineData(301)]
    [InlineData(3600)]
    public void Episodes_further_apart_than_the_cooldown_raise_separate_alerts(int gapSeconds)
    {
        var first = Episode(start: 0, last: 50, end: 60);
        var second = Episode(start: 60 + gapSeconds, last: 60 + gapSeconds + 40, end: 60 + gapSeconds + 50);

        var alerts = _policy.BuildAlerts([first, second]);

        alerts.Select(a => (a.StartTs, a.EpisodeCount)).Should().Equal((At(0), 1), (At(60 + gapSeconds), 1));
    }

    [Fact]
    public void Cooldown_restarts_after_each_merged_episode()
    {
        // Each gap is 200 s, but episode 3 starts 600 s after episode 1 ended: still one alert.
        var episodes = new[]
        {
            Episode(start: 0, last: 40, end: 50),
            Episode(start: 250, last: 290, end: 300),
            Episode(start: 500, last: 540, end: 550),
        };

        _policy.BuildAlerts(episodes).Should().ContainSingle().Which.EpisodeCount.Should().Be(3);
    }

    [Fact]
    public void Peak_keeps_the_earliest_occurrence_on_a_tie()
    {
        var alert = _policy.BuildAlerts([
            Episode(start: 0, last: 40, end: 50, peak: 90, peakAt: 10),
            Episode(start: 100, last: 140, end: 150, peak: 90, peakAt: 120),
        ]).Single();

        alert.PeakTs.Should().Be(At(10));
    }

    [Fact]
    public void Lowest_value_is_the_peak_for_below_conditions()
    {
        var alert = _policy.BuildAlerts([
            Episode(start: 0, last: 40, end: 50, peak: 10, peakAt: 10, direction: PeakDirection.Lowest),
            Episode(start: 100, last: 140, end: 150, peak: 5, peakAt: 120, direction: PeakDirection.Lowest),
        ]).Single();

        (alert.Peak, alert.PeakTs).Should().Be((5, At(120)));
    }

    [Fact]
    public void Merging_an_open_episode_leaves_the_alert_open()
    {
        var alert = _policy.BuildAlerts([
            Episode(start: 0, last: 40, end: 50),
            Episode(start: 100, last: 200, end: 200, isOpen: true),
        ]).Single();

        alert.IsOpen.Should().BeTrue();
        alert.EndTs.Should().Be(At(200));
    }

    [Fact]
    public void Cooldown_is_tracked_per_rule_and_series()
    {
        var pump02 = new SeriesKey("PUMP-02", "temperature");
        var ruleB = new RuleId("R-B");

        var alerts = _policy.BuildAlerts([
            Episode(start: 0, last: 40, end: 50),
            Episode(start: 60, last: 100, end: 110, series: pump02),
            Episode(start: 60, last: 100, end: 110, rule: ruleB),
        ]);

        alerts.Should().HaveCount(3);
        alerts.Select(a => (a.RuleId, a.Series)).Should().Equal((RuleA, Pump01), (RuleA, pump02), (ruleB, Pump01));
    }

    [Fact]
    public void Result_does_not_depend_on_episode_order()
    {
        var episodes = new[]
        {
            Episode(start: 0, last: 40, end: 50),
            Episode(start: 100, last: 140, end: 150),
            Episode(start: 1000, last: 1040, end: 1050),
            Episode(start: 1100, last: 1140, end: 1150, series: new SeriesKey("FAN-03", "temperature")),
        };

        _policy.BuildAlerts(episodes.Reverse()).Should().Equal(_policy.BuildAlerts(episodes));
    }

    [Fact]
    public void Zero_cooldown_merges_nothing_that_does_not_touch()
    {
        var alerts = new AlertCooldownPolicy(TimeSpan.Zero).BuildAlerts([
            Episode(start: 0, last: 40, end: 50),
            Episode(start: 60, last: 100, end: 110),
        ]);

        alerts.Should().HaveCount(2);
    }

    [Fact]
    public void Negative_cooldown_is_rejected()
    {
        var act = () => new AlertCooldownPolicy(TimeSpan.FromSeconds(-1));

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    private static DateTimeOffset At(int seconds) => T0.AddSeconds(seconds);

    private static SustainedEpisode Episode(
        int start,
        int last,
        int end,
        double peak = 90,
        int? peakAt = null,
        bool isOpen = false,
        RuleId? rule = null,
        SeriesKey? series = null,
        PeakDirection direction = PeakDirection.Highest) =>
        new(
            rule ?? RuleA,
            series ?? Pump01,
            At(start),
            At(last),
            At(end),
            isOpen,
            peak,
            At(peakAt ?? start),
            ReadingCount: ((last - start) / 10) + 1,
            RequiredDuration: TimeSpan.FromSeconds(30),
            direction);
}