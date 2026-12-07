using Microsoft.Extensions.Logging.Abstractions;
using SensorRules.Application.Services.Ingestion;
using SensorRules.Application.Tests.Ingestion;
using SensorRules.Domain.Alerting;
using SensorRules.Domain.Entities;
using SensorRules.Domain.Evaluation;
using SensorRules.Domain.Ingestion;
using SensorRules.Domain.Rules;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Application.Tests.Evaluation;

/// <summary>
/// Property: the order of the input lines does not matter. Raw lines of the supplied file are shuffled and
/// pushed through the whole pipeline (parse, validate, de-duplicate, evaluate, build alerts); every outcome
/// must be identical to the unshuffled run.
/// </summary>
/// <remarks>
/// The one exception is by design: for a <em>conflicting</em> duplicate (same key, different value) the first
/// occurrence wins, so which value is kept depends on order. Those keys are removed from the input first;
/// first-wins itself is covered by the deduplication tests.
/// </remarks>
public sealed class InputOrderPropertyTests
{
    private const int Shuffles = 50;

    [Fact]
    public async Task Shuffled_input_lines_give_identical_rejections_classifications_violations_and_alerts()
    {
        var (_, rules) = await SuppliedData.LoadAsync();
        var lines = await File.ReadAllLinesAsync(TestData.ReadingsPath);
        var stableLines = await WithoutConflictingDuplicatesAsync(lines);
        var expected = await RunAsync(stableLines, rules);

        expected.Classified.Should().HaveCount(2100 - 8, "the 8 keys with conflicting duplicates were removed");
        expected.Alerts.Should().NotBeEmpty();

        for (var seed = 1; seed <= Shuffles; seed++)
        {
            var random = new Random(seed);
            var shuffled = stableLines.OrderBy(_ => random.Next()).ToArray();

            var actual = await RunAsync(shuffled, rules);

            actual.Should().BeEquivalentTo(expected, options => options.WithStrictOrdering(), $"shuffle seed {seed}");
        }
    }

    [Fact]
    public async Task Conflicting_duplicates_are_the_only_order_dependent_input()
    {
        var lines = await File.ReadAllLinesAsync(TestData.ReadingsPath);
        var ingestion = await IngestAsync(lines);
        var reversed = await IngestAsync(lines.Reverse().ToArray());

        var keptValues = ingestion.Readings.ToDictionary(r => r.Key, r => r.Value);
        var reversedValues = reversed.Readings.ToDictionary(r => r.Key, r => r.Value);
        var differing = keptValues.Keys.Where(k => keptValues[k] != reversedValues[k]).ToHashSet();

        // Set comparisons: structural equivalence over 2,100 keys would be quadratic.
        differing.SetEquals(ingestion.Duplicates.Where(d => d.Kind == DuplicateKind.Conflicting).Select(d => d.Kept.Key))
            .Should().BeTrue("exactly the keys with conflicting duplicates keep a different value when the order changes");
        differing.Should().HaveCount(8);
        reversedValues.Keys.ToHashSet().SetEquals(keptValues.Keys).Should().BeTrue("the set of stored keys never depends on order");
    }

    private static async Task<string[]> WithoutConflictingDuplicatesAsync(string[] lines)
    {
        var ingestion = await IngestAsync(lines);
        var conflictingLines = ingestion.Duplicates
            .Where(d => d.Kind == DuplicateKind.Conflicting)
            .SelectMany(d => new[] { d.Kept.SourceLine, d.Dropped.SourceLine })
            .ToHashSet();

        conflictingLines.Should().HaveCount(16, "8 conflicting pairs in the supplied file");
        return lines.Where((_, index) => !conflictingLines.Contains(index + 1)).ToArray();
    }

    private static Task<IngestionResult> IngestAsync(string[] lines) =>
        new IngestionService(new ReadingValidator(SuppliedData.Limits), NullLogger<IngestionService>.Instance)
            .RunAsync(new InMemoryReadingSource(lines));

    /// <summary>Everything the pipeline derives, without line numbers (which a shuffle changes by definition).</summary>
    private static async Task<Outcome> RunAsync(string[] lines, RuleSet rules)
    {
        var ingestion = await IngestAsync(lines);
        var results = new RuleEngine().EvaluateAll(ingestion.Readings, rules);
        var alerts = new AlertCooldownPolicy(AlertCooldownPolicy.DefaultCooldown).BuildAlerts(results.SelectMany(r => r.Episodes));

        return new Outcome(
            ingestion.Statistics.RejectionsByReason.OrderBy(r => r.Key).Select(r => $"{r.Key}={r.Value}").ToList(),
            ingestion.Statistics.DuplicatesRemoved,
            results.SelectMany(r => r.Readings)
                .OrderBy(c => c.Reading.Key.ToString(), StringComparer.Ordinal)
                .Select(c => $"{c.Reading.Key} {c.Reading.Value:R} {c.Status} [{string.Join(" | ", c.Violations.Select(v => $"{v.RuleId}: {v.Reason}"))}]")
                .ToList(),
            alerts.Select(a => a.ToString()).ToList());
    }

    private sealed record Outcome(IReadOnlyList<string> Rejections, int Duplicates, IReadOnlyList<string> Classified, IReadOnlyList<string> Alerts);
}