using Microsoft.EntityFrameworkCore;
using SensorRules.Application.Abstractions.External;
using SensorRules.Domain.Entities;
using SensorRules.Domain.Evaluation;
using SensorRules.Domain.Repositories;
using SensorRules.Domain.ValueObjects;
using SensorRules.Infrastructure.Persistence.Models;

namespace SensorRules.Infrastructure.Persistence.Repositories;

public sealed class RuleEvaluationRepository(SensorRulesDbContext db) : IRuleEvaluationRepository
{
    public async Task ReplaceForSeriesAsync(
        SeriesKey series, IReadOnlyCollection<RuleEvaluation> evaluations, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(evaluations);

        await db.RuleEvaluations
            .Where(e => e.DeviceId == series.DeviceId && e.Metric == series.Metric)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        db.RuleEvaluations.AddRange(evaluations.Select(e => new RuleEvaluationRow
        {
            DeviceId = e.Reading.DeviceId,
            Metric = e.Reading.Metric,
            TsTicks = Ticks.From(e.Reading.Timestamp),
            Seq = e.Reading.Seq,
            RuleId = e.RuleId.Value,
            Violated = e.Violated,
            Reason = e.Violation?.Reason,
        }));

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        db.ChangeTracker.Clear();
    }

    public Task<int> CountAsync(CancellationToken cancellationToken = default) =>
        db.RuleEvaluations.CountAsync(cancellationToken);
}