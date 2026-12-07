using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SensorRules.Application.Ingestion;
using SensorRules.Application.Ports;
using SensorRules.Application.Processing;
using SensorRules.Application.Rules;
using SensorRules.Domain.Alerting;
using SensorRules.Domain.Evaluation;
using SensorRules.Domain.Ingestion;
using SensorRules.Domain.Rules.Operators;
using SensorRules.Infrastructure.Persistence;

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
        Func<IAlertStore, IAlertStore>? decorateAlertStore = null,
        MetricLimits? limits = null)
    {
        await using var context = CreateContext();
        IAlertStore alertStore = new EfAlertStore(context);
        if (decorateAlertStore is not null)
        {
            alertStore = decorateAlertStore(alertStore);
        }

        var handler = new ProcessReadingsHandler(
            new RuleSetLoader(new OperatorRegistry(BuiltInOperators.Create()), NullLogger<RuleSetLoader>.Instance),
            new IngestionPipeline(new ReadingValidator(limits ?? SuppliedData.Limits), NullLogger<IngestionPipeline>.Instance),
            new RuleEngine(),
            new AlertCooldownPolicy(cooldown ?? AlertCooldownPolicy.DefaultCooldown),
            new EfReadingStore(context),
            new EfEvaluationStore(context),
            alertStore,
            new EfProcessingRunStore(context),
            new EfUnitOfWork(context),
            TimeProvider.System,
            NullLogger<ProcessReadingsHandler>.Instance);

        return await handler.ProcessAsync(source, rules);
    }

    /// <summary>Everything stored, read through a fresh context.</summary>
    public async Task<StoredState> SnapshotAsync()
    {
        await using var context = CreateContext();
        return new StoredState(
            await new EfReadingStore(context).GetTotalsAsync(),
            await new EfEvaluationStore(context).CountAsync(),
            await new EfAlertStore(context).GetAllAsync(),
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
