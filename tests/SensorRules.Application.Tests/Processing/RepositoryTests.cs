using SensorRules.Domain.Alerting;
using SensorRules.Domain.Entities;
using SensorRules.Domain.Evaluation;
using SensorRules.Domain.Repositories;
using SensorRules.Domain.Rules;
using SensorRules.Domain.ValueObjects;
using SensorRules.Infrastructure.Persistence;
using SensorRules.Infrastructure.Persistence.Repositories;

namespace SensorRules.Application.Tests.Processing;

public sealed class RepositoryTests : IAsyncLifetime
{
    private static readonly SeriesKey Pump01 = new("PUMP-01", "temperature");
    private static readonly DateTimeOffset T0 = new(2025, 6, 1, 8, 0, 0, TimeSpan.Zero);

    private TestDatabase _database = null!;

    public async Task InitializeAsync() => _database = await TestDatabase.CreateAsync();

    public async Task DisposeAsync() => await _database.DisposeAsync();

    [Fact]
    public async Task Stored_value_wins_over_a_later_reading_with_the_same_key()
    {
        await using (var context = _database.CreateContext())
        {
            await new ReadingRepository(context).AddNewAsync([Reading(0, 1, value: 70)], Guid.NewGuid());
        }

        await using (var context = _database.CreateContext())
        {
            var store = new ReadingRepository(context);
            var inserted = await store.AddNewAsync([Reading(0, 1, value: 99), Reading(10, 2, value: 71)], Guid.NewGuid());

            inserted.Select(r => r.Seq).Should().Equal(2);
            (await store.GetSeriesAsync(Pump01)).Select(r => r.Value).Should().Equal(70, 71);
        }
    }

    [Fact]
    public async Task Timestamps_round_trip_exactly_and_series_come_back_in_event_time_order()
    {
        var precise = T0.AddTicks(1_234_567);
        await using var context = _database.CreateContext();
        var store = new ReadingRepository(context);

        await store.AddNewAsync(
            [
                new SensorReading(new ReadingKey("PUMP-01", "temperature", precise, 5), 1, 1),
                Reading(0, 9, value: 2),
                Reading(0, 3, value: 3),
            ],
            Guid.NewGuid());

        var series = await store.GetSeriesAsync(Pump01);
        series.Select(r => (r.Timestamp, r.Seq)).Should().Equal((T0, 3), (T0, 9), (precise, 5));
        series.Should().OnlyContain(r => r.Timestamp.Offset == TimeSpan.Zero);
    }

    [Fact]
    public async Task Statuses_and_totals()
    {
        await using var context = _database.CreateContext();
        var store = new ReadingRepository(context);
        var a = Reading(0, 1, 70);
        var b = Reading(10, 2, 90);
        await store.AddNewAsync([a, b], Guid.NewGuid());

        await store.SetStatusesAsync(Pump01, [
            new ClassifiedReading(a, ReadingStatus.Acceptable, []),
            new ClassifiedReading(b, ReadingStatus.Unacceptable, []),
        ]);

        (await store.GetTotalsAsync()).Should().Be(new ReadingTotals(2, 1, 1));
    }

    [Fact]
    public async Task Alert_replacement_reports_raised_updated_unchanged_and_removed()
    {
        var kept = Alert(start: 0, end: 60);
        var changed = Alert(start: 1000, end: 1060);
        var dropped = Alert(start: 2000, end: 2060);
        await using var context = _database.CreateContext();
        var store = new AlertRepository(context);
        await store.ReplaceForSeriesAsync(Pump01, [kept, changed, dropped]);

        var fresh = Alert(start: 3000, end: 3060);
        var changes = await store.ReplaceForSeriesAsync(Pump01, [kept, changed with { EndTs = T0.AddSeconds(1200) }, fresh]);

        changes.Raised.Should().Equal(fresh);
        changes.Updated.Should().ContainSingle().Which.Id.Should().Be(changed.Id);
        changes.Unchanged.Should().Be(1);
        changes.Removed.Should().Be(1);
        (await store.GetAllAsync()).Select(x => x.Id).Should().Equal(kept.Id, changed.Id, fresh.Id);
    }

    [Fact]
    public async Task Alerts_of_other_series_are_left_alone()
    {
        await using var context = _database.CreateContext();
        var store = new AlertRepository(context);
        var other = Alert(start: 0, end: 60) with { Series = new SeriesKey("PUMP-02", "temperature") };
        other = other with { Id = AlertId.From(other.RuleId, other.Series, other.StartTs) };
        await store.ReplaceForSeriesAsync(other.Series, [other]);

        await store.ReplaceForSeriesAsync(Pump01, []);

        (await store.GetAllAsync()).Should().Equal(other);
    }

    private static SensorReading Reading(int seconds, long seq, double value) =>
        new(new ReadingKey("PUMP-01", "temperature", T0.AddSeconds(seconds), seq), value, (int)seq);

    private static Alert Alert(int start, int end)
    {
        var rule = new RuleId("R-1");
        return new Alert(
            AlertId.From(rule, Pump01, T0.AddSeconds(start)), rule, Pump01,
            T0.AddSeconds(start), T0.AddSeconds(end), false, 90, T0.AddSeconds(start), 1, T0.AddSeconds(start + 30));
    }
}