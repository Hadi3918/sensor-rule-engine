using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SensorRules.Application.Abstractions.External;
using SensorRules.Application.Commands.ProcessReadings;
using SensorRules.Application.Services.Ingestion;
using SensorRules.Application.Services.Processing;
using SensorRules.Application.Services.Rules;
using SensorRules.Domain.Alerting;
using SensorRules.Domain.Entities;
using SensorRules.Domain.Evaluation;
using SensorRules.Domain.Ingestion;
using SensorRules.Domain.Repositories;
using SensorRules.Domain.Rules.Operators;
using SensorRules.Domain.ValueObjects;
using SensorRules.Infrastructure.Persistence;
using SensorRules.Infrastructure.Persistence.Repositories;

namespace SensorRules.Application.Tests.Processing;

/// <summary>
/// A temporary SQLite file. Each <see cref="ProcessAsync"/> call uses a fresh DbContext and handler, so a second
/// call behaves like a second process run against the same database.
/// </summary>
internal sealed class TestDatabase : IAsyncDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"sensor-rules-{Guid.NewGuid():N}.db");

    private TestDatabase()
    {
    }

    public static async Task<TestDatabase> CreateAsync()
    {
        var database = new TestDatabase();
        await using var context = database.CreateContext();
        await context.Database.EnsureCreatedAsync();
        return database;
    }

    public SensorRulesDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<SensorRulesDbContext>().UseSqlite($"Data Source={_path};Pooling=False").Options);

    public async Task<ProcessingOutcome> ProcessAsync(
        IReadingSource source,
        IRuleSource rules,
        TimeSpan? cooldown = null,
        Func<IAlertRepository, IAlertRepository>? decorateAlertStore = null,
        MetricLimits? limits = null)
    {
        await using var context = CreateContext();
        IAlertRepository alertStore = new AlertRepository(context);
        if (decorateAlertStore is not null)
        {
            alertStore = decorateAlertStore(alertStore);
        }

        var handler = new ReadingProcessingService(
            new RuleSetService(new OperatorRegistry(BuiltInOperators.Create()), NullLogger<RuleSetService>.Instance),
            new IngestionService(new ReadingValidator(limits ?? SuppliedData.Limits), NullLogger<IngestionService>.Instance),
            new RuleEngine(),
            new AlertCooldownPolicy(cooldown ?? AlertCooldownPolicy.DefaultCooldown),
            new ReadingRepository(context),
            new RuleEvaluationRepository(context),
            alertStore,
            new ProcessingRunRepository(context),
            new UnitOfWork(context),
            TimeProvider.System,
            NullLogger<ReadingProcessingService>.Instance);

        return await handler.ProcessAsync(source, rules);
    }

    /// <summary>Everything stored, read through a fresh context.</summary>
    public async Task<StoredState> SnapshotAsync()
    {
        await using var context = CreateContext();
        return new StoredState(
            await new ReadingRepository(context).GetTotalsAsync(),
            await new RuleEvaluationRepository(context).CountAsync(),
            await new AlertRepository(context).GetAllAsync(),
            await context.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM ProcessingRuns").SingleAsync());
    }

    public ValueTask DisposeAsync()
    {
        SqliteConnection.ClearAllPools();
        File.Delete(_path);
        return ValueTask.CompletedTask;
    }
}

internal sealed record StoredState(ReadingTotals Readings, int RuleEvaluations, IReadOnlyList<Alert> Alerts, int Runs);

internal sealed class InMemoryRuleSource(params RuleDefinition[] definitions) : IRuleSource
{
    public string Description => "in-memory rules";

    public Task<IReadOnlyList<RuleDefinition>> LoadAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RuleDefinition>>(definitions);
}