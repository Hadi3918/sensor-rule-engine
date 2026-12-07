using Microsoft.Extensions.Logging.Abstractions;
using SensorRules.Application.Ingestion;
using SensorRules.Application.Rules;
using SensorRules.Domain.Evaluation;
using SensorRules.Domain.Ingestion;
using SensorRules.Domain.Readings;
using SensorRules.Domain.Rules;
using SensorRules.Domain.Rules.Operators;
using SensorRules.Infrastructure.Ingestion;
using SensorRules.Infrastructure.Rules;

namespace SensorRules.Application.Tests.Evaluation;

/// <summary>
/// Evaluates the supplied readings against the seed rules end to end. Expected numbers come from an
/// independent re-implementation of the policies (not from this code), so they check correctness rather
/// than lock in whatever the engine happens to output.
/// </summary>
public sealed class SuppliedDataEvaluationTests
{
    private static readonly MetricLimits Limits = new(new Dictionary<string, ValueRange>
    {
        ["temperature"] = new(-50, 200),
        ["pressure"] = new(0, 100),
        ["vibration"] = new(-50, 50),
    });

    [Fact]
    public async Task Classification_matches_the_independent_oracle()
    {
        var (readings, rules) = await LoadAsync();

        var results = new RuleEngine().EvaluateAll(readings, rules);

        rules.All.Should().HaveCount(11);
        rules.Enabled.Should().HaveCount(10);
        results.Sum(r => r.Readings.Count).Should().Be(2100);
        results.Sum(r => r.Evaluations.Count).Should().Be(4619);
        results.Sum(r => r.AcceptableCount).Should().Be(1904);
        results.Sum(r => r.UnacceptableCount).Should().Be(196);
        results.Sum(r => r.ViolationCount).Should().Be(202);

        results.SelectMany(r => r.Evaluations).Where(e => e.Violated)
            .GroupBy(e => e.RuleId.Value)
            .ToDictionary(g => g.Key, g => g.Count())
            .Should().BeEquivalentTo(new Dictionary<string, int>
            {
                ["R-PRESS-COMP01-SUST"] = 39,
                ["R-PRESS-DEADBAND"] = 7,
                ["R-PRESS-LOW"] = 7,
                ["R-PRESS-PUMP02-SUST"] = 75,
                ["R-TEMP-COLD"] = 3,
                ["R-TEMP-HIGH"] = 11,
                ["R-VIB-CRIT"] = 7,
                ["R-VIB-FAN03-SUST"] = 53,
            });
    }

    [Fact]
    public async Task Sustained_episodes_match_the_independent_oracle()
    {
        var (readings, rules) = await LoadAsync();

        var episodes = new RuleEngine().EvaluateAll(readings, rules).SelectMany(r => r.Episodes).ToList();

        episodes.Should().HaveCount(10);
        episodes.Where(e => e.Qualifies)
            .Select(e => (e.RuleId.Value, Start: Clock(e.StartTs), Last: Clock(e.LastViolatingTs), End: Clock(e.EndTs), e.ReadingCount, e.Peak))
            .Should().BeEquivalentTo(new[]
            {
                ("R-PRESS-COMP01-SUST", "08:07:10", "08:08:10", "08:08:20", 7, 5.289),
                ("R-PRESS-COMP01-SUST", "08:15:20", "08:18:50", "08:19:00", 22, 6.037),
                ("R-PRESS-COMP01-SUST", "08:20:10", "08:21:40", "08:21:50", 10, 5.599),
                ("R-VIB-FAN03-SUST", "08:25:20", "08:33:00", "08:33:10", 47, 6.278),
                ("R-VIB-FAN03-SUST", "08:33:40", "08:34:00", "08:34:10", 3, 4.832),
                ("R-VIB-FAN03-SUST", "08:34:20", "08:34:40", "08:34:50", 3, 4.708),
                ("R-PRESS-PUMP02-SUST", "08:18:30", "08:30:50", "08:31:00", 75, 11.088),
            });
        episodes.Should().OnlyContain(e => !e.IsOpen);
    }

    [Fact]
    public async Task Shuffling_the_supplied_readings_changes_nothing()
    {
        var (readings, rules) = await LoadAsync();
        var engine = new RuleEngine();
        var expected = engine.EvaluateAll(readings, rules);

        foreach (var seed in new[] { 7, 42, 2025 })
        {
            var random = new Random(seed);
            var shuffled = readings.OrderBy(_ => random.Next()).ToList();

            engine.EvaluateAll(shuffled, rules).Should().BeEquivalentTo(
                expected,
                options => options.ComparingRecordsByMembers().WithStrictOrdering(),
                $"seed {seed}");
        }
    }

    private static string Clock(DateTimeOffset value) => value.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);

    private static async Task<(IReadOnlyList<SensorReading> Readings, RuleSet Rules)> LoadAsync()
    {
        var ingestion = await new IngestionPipeline(new ReadingValidator(Limits), NullLogger<IngestionPipeline>.Instance)
            .RunAsync(new JsonlFileReadingSource(TestData.ReadingsPath));

        var loader = new RuleSetLoader(new OperatorRegistry(BuiltInOperators.Create()), NullLogger<RuleSetLoader>.Instance);
        var load = loader.Load(await new JsonFileRuleSource(TestData.RulesPath).LoadAsync());
        load.Rejected.Should().BeEmpty();

        return (ingestion.Readings, load.RuleSet);
    }
}
