using SensorRules.Application.Abstractions.External;
using SensorRules.Application.Services.Rules;
using SensorRules.Application.Tests.Ingestion;
using SensorRules.Domain.Alerting;
using SensorRules.Domain.Entities;
using SensorRules.Domain.Repositories;
using SensorRules.Domain.ValueObjects;
using SensorRules.Infrastructure.ExternalServices.Files;
using static SensorRules.Application.Tests.Ingestion.InMemoryReadingSource;

namespace SensorRules.Application.Tests.Processing;

/// <summary>Re-processing with new data, changed rules, a changed cooldown, and failures.</summary>
public sealed class ReprocessingScenarioTests : IAsyncLifetime
{
    private static readonly RuleDefinition Overheating = new()
    {
        Id = "R-SUST",
        Name = "Overheating Sustained",
        Metric = "temperature",
        DeviceId = "PUMP-01",
        Operator = "SustainedAbove",
        Threshold = 80,
        DurationSeconds = 30,
    };

    private TestDatabase _database = null!;

    public async Task InitializeAsync() => _database = await TestDatabase.CreateAsync();

    public async Task DisposeAsync() => await _database.DisposeAsync();

    [Fact]
    public async Task Late_reading_inside_an_episode_updates_the_alert_in_place()
    {
        await _database.ProcessAsync(
            new InMemoryReadingSource(At(0, 85, 1), At(10, 85, 2), At(20, 85, 3), At(30, 85, 4), At(50, 70, 6)),
            new InMemoryRuleSource(Overheating));
        var before = (await _database.SnapshotAsync()).Alerts.Single();

        // Arrives a run later and fills the gap at t=40 with a new maximum.
        var outcome = await _database.ProcessAsync(new InMemoryReadingSource(At(40, 92, 5)), new InMemoryRuleSource(Overheating));

        outcome.NewReadingsStored.Should().Be(1);
        outcome.Alerts.Raised.Should().BeEmpty();
        var updated = outcome.Alerts.Updated.Should().ContainSingle().Subject;
        updated.Id.Should().Be(before.Id);
        updated.Peak.Should().Be(92);
        (await _database.SnapshotAsync()).Alerts.Should().ContainSingle().Which.Should().Be(updated);
    }

    [Fact]
    public async Task Late_reading_that_moves_the_episode_start_replaces_the_alert_without_duplicating_it()
    {
        await _database.ProcessAsync(
            new InMemoryReadingSource(At(10, 85, 2), At(20, 85, 3), At(30, 85, 4), At(40, 85, 5), At(50, 70, 6)),
            new InMemoryRuleSource(Overheating));

        var outcome = await _database.ProcessAsync(new InMemoryReadingSource(At(0, 88, 1)), new InMemoryRuleSource(Overheating));

        outcome.Alerts.Raised.Should().ContainSingle().Which.StartTs.Should().Be(Time(0));
        outcome.Alerts.Removed.Should().Be(1);
        (await _database.SnapshotAsync()).Alerts.Should().ContainSingle();
    }

    [Fact]
    public async Task Late_reading_that_breaks_an_episode_removes_its_alert()
    {
        await _database.ProcessAsync(
            new InMemoryReadingSource(At(0, 85, 1), At(10, 85, 2), At(20, 85, 3), At(30, 85, 4), At(40, 70, 6)),
            new InMemoryRuleSource(Overheating));

        // Same timestamp as an existing reading but a later seq, so it is a different reading. It sorts after the
        // 85 at t=10 and ends the episode there, which leaves two episodes too short to violate the rule.
        var outcome = await _database.ProcessAsync(new InMemoryReadingSource(At(10, 60, 9)), new InMemoryRuleSource(Overheating));

        outcome.Alerts.Removed.Should().Be(1);
        var stored = await _database.SnapshotAsync();
        stored.Alerts.Should().BeEmpty();
        stored.Readings.Unacceptable.Should().Be(0);
    }

    [Fact]
    public async Task Disabling_a_rule_re_evaluates_every_series_once()
    {
        var rulesPath = Path.Combine(Path.GetTempPath(), $"rules-{Guid.NewGuid():N}.json");
        try
        {
            await _database.ProcessAsync(new JsonlFileReadingSource(TestData.ReadingsPath), new JsonFileRuleSource(TestData.RulesPath));

            var seed = await File.ReadAllTextAsync(TestData.RulesPath);
            await File.WriteAllTextAsync(rulesPath, DisableRule(seed, "R-PRESS-PUMP02-SUST"));

            var changed = await _database.ProcessAsync(new JsonlFileReadingSource(TestData.ReadingsPath), new JsonFileRuleSource(rulesPath));

            changed.FullReevaluation.Should().BeTrue();
            changed.NewReadingsStored.Should().Be(0);
            changed.SeriesEvaluated.Should().Be(10);
            changed.Alerts.Removed.Should().Be(1);
            changed.StoredAlerts.Should().Be(3);
            changed.ReadingTotals.Unacceptable.Should().BeLessThan(196);
            changed.ReadingTotals.Stored.Should().Be(2100);

            var again = await _database.ProcessAsync(new JsonlFileReadingSource(TestData.ReadingsPath), new JsonFileRuleSource(rulesPath));

            again.FullReevaluation.Should().BeFalse("the rules are the same as in the previous run");
            again.SeriesEvaluated.Should().Be(0);
        }
        finally
        {
            File.Delete(rulesPath);
        }
    }

    [Fact]
    public async Task Changing_the_cooldown_re_evaluates_alerts()
    {
        await _database.ProcessAsync(new JsonlFileReadingSource(TestData.ReadingsPath), new JsonFileRuleSource(TestData.RulesPath));

        // With a 60 s cooldown the COMP-01 episodes 70 s apart are no longer merged; FAN-03's (30 s and 10 s apart) still are.
        var outcome = await _database.ProcessAsync(
            new JsonlFileReadingSource(TestData.ReadingsPath), new JsonFileRuleSource(TestData.RulesPath), cooldown: TimeSpan.FromSeconds(60));

        outcome.FullReevaluation.Should().BeTrue();
        outcome.Alerts.Raised.Should().ContainSingle().Which.StartTs.TimeOfDay.Should().Be(new TimeSpan(8, 20, 10));
        outcome.Alerts.Updated.Should().ContainSingle().Which.EpisodeCount.Should().Be(1);
        outcome.StoredAlerts.Should().Be(5);
    }

    [Fact]
    public async Task Failure_during_processing_stores_nothing()
    {
        var act = () => _database.ProcessAsync(
            new JsonlFileReadingSource(TestData.ReadingsPath),
            new JsonFileRuleSource(TestData.RulesPath),
            decorateAlertStore: inner => new FailingAlertStore(inner));

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("simulated*");
        var stored = await _database.SnapshotAsync();
        stored.Readings.Stored.Should().Be(0, "the run's transaction was rolled back");
        stored.RuleEvaluations.Should().Be(0);
        stored.Runs.Should().Be(0);
    }

    [Fact]
    public async Task Unreadable_rules_stop_processing_before_anything_is_stored()
    {
        var act = () => _database.ProcessAsync(
            new JsonlFileReadingSource(TestData.ReadingsPath), new JsonFileRuleSource(TestData.RulesPath + ".missing"));

        await act.Should().ThrowAsync<RuleSourceException>();
        (await _database.SnapshotAsync()).Readings.Stored.Should().Be(0);
    }

    private static string At(int seconds, double value, long seq) =>
        Line("PUMP-01", "temperature", Time(seconds).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture), value, seq);

    private static DateTimeOffset Time(int seconds) => new DateTimeOffset(2025, 6, 1, 8, 0, 0, TimeSpan.Zero).AddSeconds(seconds);

    private static string DisableRule(string rulesJson, string ruleId)
    {
        var rules = System.Text.Json.Nodes.JsonNode.Parse(rulesJson)!.AsArray();
        rules.Single(r => (string?)r!["id"] == ruleId)!["enabled"] = false;
        return rules.ToJsonString();
    }

    private sealed class FailingAlertStore(IAlertRepository inner) : IAlertRepository
    {
        public Task<AlertChanges> ReplaceForSeriesAsync(
            Domain.ValueObjects.SeriesKey series, IReadOnlyCollection<Alert> alerts, CancellationToken cancellationToken = default) =>
            series.DeviceId == "PUMP-02"
                ? throw new InvalidOperationException("simulated storage failure")
                : inner.ReplaceForSeriesAsync(series, alerts, cancellationToken);

        public Task<IReadOnlyList<Alert>> GetAllAsync(CancellationToken cancellationToken = default) => inner.GetAllAsync(cancellationToken);

        public Task<IReadOnlyList<Alert>> FindAsync(AlertFilter filter, CancellationToken cancellationToken = default) =>
            inner.FindAsync(filter, cancellationToken);

        public Task<int> CountAsync(CancellationToken cancellationToken = default) => inner.CountAsync(cancellationToken);
    }
}