using Microsoft.EntityFrameworkCore;
using SensorRules.Infrastructure.Persistence.Models;

namespace SensorRules.Infrastructure.Persistence;

/// <summary>
/// SQLite schema. Every natural key is the primary key, so the database itself refuses duplicates —
/// a second line of defence behind the application-level idempotency.
/// </summary>
public sealed class SensorRulesDbContext(DbContextOptions<SensorRulesDbContext> options) : DbContext(options)
{
    internal DbSet<ReadingRow> Readings => GetReadings();

    private DbSet<ReadingRow> GetReadings()
    {
        return Set<ReadingRow>();
    }

    internal DbSet<RuleEvaluationRow> RuleEvaluations => GetRuleEvaluations();

    private DbSet<RuleEvaluationRow> GetRuleEvaluations()
    {
        return Set<RuleEvaluationRow>();
    }

    internal DbSet<AlertRow> Alerts => GetAlerts();

    private DbSet<AlertRow> GetAlerts()
    {
        return Set<AlertRow>();
    }

    internal DbSet<ProcessingRunRow> ProcessingRuns => GetProcessingRuns();

    private DbSet<ProcessingRunRow> GetProcessingRuns()
    {
        return Set<ProcessingRunRow>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<ReadingRow>(reading =>
        {
            reading.ToTable("Readings");
            reading.HasKey(r => new { r.DeviceId, r.Metric, r.TsTicks, r.Seq });
            reading.HasIndex(r => new { r.DeviceId, r.Metric, r.Status, r.TsTicks }); // aggregation over acceptable readings
        });

        modelBuilder.Entity<RuleEvaluationRow>(evaluation =>
        {
            evaluation.ToTable("RuleEvaluations");
            evaluation.HasKey(e => new { e.DeviceId, e.Metric, e.TsTicks, e.Seq, e.RuleId });
            evaluation.HasIndex(e => e.RuleId);
        });

        modelBuilder.Entity<AlertRow>(alert =>
        {
            alert.ToTable("Alerts");
            alert.HasKey(a => a.AlertId);
            alert.HasIndex(a => new { a.DeviceId, a.Metric });
            alert.HasIndex(a => a.RuleId);
        });

        modelBuilder.Entity<ProcessingRunRow>(run =>
        {
            run.ToTable("ProcessingRuns");
            run.HasKey(r => r.Id);
            run.HasIndex(r => r.RunId).IsUnique();
        });
    }
}