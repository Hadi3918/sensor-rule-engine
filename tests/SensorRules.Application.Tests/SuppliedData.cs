using Microsoft.Extensions.Logging.Abstractions;
using SensorRules.Application.Abstractions.External;
using SensorRules.Application.Services.Ingestion;
using SensorRules.Application.Services.Rules;
using SensorRules.Domain.Entities;
using SensorRules.Domain.Ingestion;
using SensorRules.Domain.Rules;
using SensorRules.Domain.Rules.Operators;
using SensorRules.Domain.ValueObjects;
using SensorRules.Infrastructure.ExternalServices.Files;

namespace SensorRules.Application.Tests;

/// <summary>The supplied readings and seed rules, ingested and loaded exactly as in production.</summary>
internal static class SuppliedData
{
    /// <summary>The physical limits configured for the supplied data.</summary>
    public static MetricLimits Limits { get; } = new(new Dictionary<string, ValueRange>
    {
        ["temperature"] = new(-50, 200),
        ["pressure"] = new(0, 100),
        ["vibration"] = new(-50, 50),
    });

    public static async Task<(IReadOnlyList<SensorReading> Readings, RuleSet Rules)> LoadAsync()
    {
        var ingestion = await new IngestionService(new ReadingValidator(Limits), NullLogger<IngestionService>.Instance)
            .RunAsync(new JsonlFileReadingSource(TestData.ReadingsPath));

        var loader = new RuleSetService(new OperatorRegistry(BuiltInOperators.Create()), NullLogger<RuleSetService>.Instance);
        var load = loader.Load(await new JsonFileRuleSource(TestData.RulesPath).LoadAsync());
        if (load.Rejected.Count > 0)
        {
            throw new InvalidOperationException("Seed rules must all load: " + string.Join("; ", load.Rejected.SelectMany(r => r.Errors)));
        }

        return (ingestion.Readings, load.RuleSet);
    }
}