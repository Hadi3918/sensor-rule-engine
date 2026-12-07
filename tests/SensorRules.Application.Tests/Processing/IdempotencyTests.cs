using SensorRules.Application.Abstractions.External;
using SensorRules.Application.Commands.ProcessReadings;
using SensorRules.Application.Services.Processing;
using SensorRules.Domain.Entities;
using SensorRules.Domain.Repositories;
using SensorRules.Domain.ValueObjects;
using SensorRules.Infrastructure.ExternalServices.Files;

namespace SensorRules.Application.Tests.Processing;

/// <summary>
/// Task requirement: processing the same input file twice must not create duplicate readings, rule results
/// or alerts. Keying strategy: readings by (deviceId, metric, ts, seq), rule results by (reading, ruleId),
/// alerts by a hash of (ruleId, deviceId, metric, first episode start) — see docs and README.
/// </summary>
public sealed class IdempotencyTests : IAsyncLifetime
{
    private TestDatabase _database = null!;

    public async Task InitializeAsync() => _database = await TestDatabase.CreateAsync();

    public async Task DisposeAsync() => await _database.DisposeAsync();

    [Fact]
    public async Task First_run_stores_everything_derived_from_the_supplied_file()
    {
        var outcome = await ProcessSuppliedFileAsync();

        outcome.NewReadingsStored.Should().Be(2100);
        outcome.AlreadyStored.Should().Be(0);
        outcome.SeriesEvaluated.Should().Be(10);
        outcome.RuleEvaluations.Should().Be(4619);
        (outcome.AcceptableEvaluated, outcome.UnacceptableEvaluated).Should().Be((1904, 196));
        outcome.RuleViolations.Should().Be(202);
        (outcome.EpisodesDetected, outcome.QualifyingEpisodes).Should().Be((10, 7));
        outcome.Alerts.Raised.Should().HaveCount(4);

        var stored = await _database.SnapshotAsync();
        stored.Readings.Should().Be(new ReadingTotals(2100, 1904, 196));
        stored.RuleEvaluations.Should().Be(4619);
        stored.Alerts.Should().HaveCount(4);
    }

    [Fact]
    public async Task Processing_the_same_file_again_changes_nothing()
    {
        await ProcessSuppliedFileAsync();
        var afterFirstRun = await _database.SnapshotAsync();

        var second = await ProcessSuppliedFileAsync();
        var afterSecondRun = await _database.SnapshotAsync();

        second.NewReadingsStored.Should().Be(0);
        second.AlreadyStored.Should().Be(2100);
        second.SeriesEvaluated.Should().Be(0);
        second.RuleEvaluations.Should().Be(0);
        second.Alerts.Raised.Should().BeEmpty();
        second.Alerts.Updated.Should().BeEmpty();
        second.Alerts.Removed.Should().Be(0);

        afterSecondRun.Readings.Should().Be(afterFirstRun.Readings);
        afterSecondRun.RuleEvaluations.Should().Be(afterFirstRun.RuleEvaluations);
        afterSecondRun.Alerts.Should().Equal(afterFirstRun.Alerts);
        afterSecondRun.Runs.Should().Be(2, "each run is still recorded for auditing");
    }

    [Fact]
    public async Task Processing_a_reordered_copy_of_the_file_changes_nothing()
    {
        await ProcessSuppliedFileAsync();
        var afterFirstRun = await _database.SnapshotAsync();

        var shuffledPath = Path.Combine(Path.GetTempPath(), $"readings-shuffled-{Guid.NewGuid():N}.jsonl");
        try
        {
            var random = new Random(99);
            var lines = (await File.ReadAllLinesAsync(TestData.ReadingsPath)).OrderBy(_ => random.Next());
            await File.WriteAllLinesAsync(shuffledPath, lines);

            var rerun = await _database.ProcessAsync(new JsonlFileReadingSource(shuffledPath), new JsonFileRuleSource(TestData.RulesPath));

            rerun.NewReadingsStored.Should().Be(0);
            (await _database.SnapshotAsync()).Should().BeEquivalentTo(afterFirstRun, o => o.Excluding(s => s.Runs));
        }
        finally
        {
            File.Delete(shuffledPath);
        }
    }

    private Task<ProcessingOutcome> ProcessSuppliedFileAsync() =>
        _database.ProcessAsync(new JsonlFileReadingSource(TestData.ReadingsPath), new JsonFileRuleSource(TestData.RulesPath));
}