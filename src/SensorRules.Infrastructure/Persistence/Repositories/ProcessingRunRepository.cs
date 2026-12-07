using Microsoft.EntityFrameworkCore;
using SensorRules.Application.Abstractions.External;
using SensorRules.Domain.Entities;
using SensorRules.Domain.Repositories;
using SensorRules.Domain.ValueObjects;
using SensorRules.Infrastructure.Persistence.Models;

namespace SensorRules.Infrastructure.Persistence.Repositories;

public sealed class ProcessingRunRepository(SensorRulesDbContext db) : IProcessingRunRepository
{
    public async Task<ProcessingRun?> GetLastAsync(CancellationToken cancellationToken = default)
    {
        var row = await db.ProcessingRuns.AsNoTracking()
            .OrderByDescending(r => r.Id)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return row is null
            ? null
            : new ProcessingRun(
                row.RunId,
                Ticks.ToUtc(row.StartedAtTicks),
                Ticks.ToUtc(row.CompletedAtTicks),
                row.Source,
                row.RulesetFingerprint,
                row.NewReadings,
                row.AlertsRaised);
    }

    public async Task AddAsync(ProcessingRun run, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        db.ProcessingRuns.Add(new ProcessingRunRow
        {
            RunId = run.RunId,
            StartedAtTicks = Ticks.From(run.StartedAt),
            CompletedAtTicks = Ticks.From(run.CompletedAt),
            Source = run.Source,
            RulesetFingerprint = run.RulesetFingerprint,
            NewReadings = run.NewReadings,
            AlertsRaised = run.AlertsRaised,
        });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        db.ChangeTracker.Clear();
    }
}