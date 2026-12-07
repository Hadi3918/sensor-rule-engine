using Microsoft.EntityFrameworkCore;
using SensorRules.Application.Abstractions.External;
using SensorRules.Domain.Alerting;
using SensorRules.Domain.Entities;
using SensorRules.Domain.Repositories;
using SensorRules.Domain.Rules;
using SensorRules.Domain.ValueObjects;
using SensorRules.Infrastructure.Persistence.Models;

namespace SensorRules.Infrastructure.Persistence.Repositories;

public sealed class AlertRepository(SensorRulesDbContext db) : IAlertRepository
{
    public async Task<AlertChanges> ReplaceForSeriesAsync(
        SeriesKey series, IReadOnlyCollection<Alert> alerts, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(alerts);

        var existing = await db.Alerts
            .Where(a => a.DeviceId == series.DeviceId && a.Metric == series.Metric)
            .ToDictionaryAsync(a => a.AlertId, cancellationToken)
            .ConfigureAwait(false);

        var raised = new List<Alert>();
        var updated = new List<Alert>();
        var unchanged = 0;

        foreach (var alert in alerts)
        {
            if (!existing.Remove(alert.Id.Value, out var row))
            {
                db.Alerts.Add(ToRow(alert));
                raised.Add(alert);
            }
            else if (ToAlert(row) == alert)
            {
                unchanged++;
            }
            else
            {
                Apply(alert, row);
                updated.Add(alert);
            }
        }

        // Whatever is left no longer follows from the data and rules (e.g. its rule was disabled).
        db.Alerts.RemoveRange(existing.Values);

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        db.ChangeTracker.Clear();
        return new AlertChanges(raised, updated, unchanged, existing.Count);
    }

    public async Task<IReadOnlyList<Alert>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var rows = await db.Alerts.AsNoTracking()
            .OrderBy(a => a.StartTicks).ThenBy(a => a.AlertId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.Select(ToAlert).ToList();
    }

    public Task<int> CountAsync(CancellationToken cancellationToken = default) => db.Alerts.CountAsync(cancellationToken);

    internal static Alert ToAlert(AlertRow row) => new(
        new AlertId(row.AlertId),
        new RuleId(row.RuleId),
        new SeriesKey(row.DeviceId, row.Metric),
        Ticks.ToUtc(row.StartTicks),
        Ticks.ToUtc(row.EndTicks),
        row.IsOpen,
        row.Peak,
        Ticks.ToUtc(row.PeakTicks),
        row.EpisodeCount,
        Ticks.ToUtc(row.RaisedAtTicks));

    private static AlertRow ToRow(Alert alert)
    {
        var row = new AlertRow { AlertId = alert.Id.Value, RuleId = alert.RuleId.Value, DeviceId = alert.Series.DeviceId, Metric = alert.Series.Metric };
        Apply(alert, row);
        return row;
    }

    private static void Apply(Alert alert, AlertRow row)
    {
        row.RuleId = alert.RuleId.Value;
        row.DeviceId = alert.Series.DeviceId;
        row.Metric = alert.Series.Metric;
        row.StartTicks = Ticks.From(alert.StartTs);
        row.EndTicks = Ticks.From(alert.EndTs);
        row.IsOpen = alert.IsOpen;
        row.Peak = alert.Peak;
        row.PeakTicks = Ticks.From(alert.PeakTs);
        row.EpisodeCount = alert.EpisodeCount;
        row.RaisedAtTicks = Ticks.From(alert.RaisedAtTs);
    }

    public async Task<IReadOnlyList<Alert>> FindAsync(AlertFilter filter, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var query = db.Alerts.AsNoTracking();
        if (filter.DeviceId is { } deviceId)
        {
            query = query.Where(a => a.DeviceId == deviceId);
        }

        if (filter.Metric is { } metric)
        {
            query = query.Where(a => a.Metric == metric);
        }

        if (filter.RuleId is { } ruleId)
        {
            query = query.Where(a => a.RuleId == ruleId);
        }

        var rows = await query.OrderBy(a => a.StartTicks).ThenBy(a => a.AlertId).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(AlertRepository.ToAlert).ToList();
    }
}