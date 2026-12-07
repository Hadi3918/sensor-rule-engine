using Microsoft.EntityFrameworkCore;
using SensorRules.Application.Ports;
using SensorRules.Domain.Aggregation;
using SensorRules.Domain.Alerting;
using SensorRules.Domain.Evaluation;
using SensorRules.Domain.Readings;

namespace SensorRules.Infrastructure.Persistence;

public sealed class EfReadingQueries(SensorRulesDbContext db) : IReadingQueries
{
    public async Task<IReadOnlyList<TimedValue>> GetAcceptableValuesAsync(
        SeriesKey series, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default)
    {
        long fromTicks = Ticks.From(from), toTicks = Ticks.From(to);

        // Served by the (DeviceId, Metric, Status, TsTicks) index.
        var rows = await db.Readings.AsNoTracking()
            .Where(r => r.DeviceId == series.DeviceId && r.Metric == series.Metric
                && r.Status == (int)ReadingStatus.Acceptable
                && r.TsTicks >= fromTicks && r.TsTicks < toTicks)
            .Select(r => new { r.TsTicks, r.Value })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.Select(r => new TimedValue(Ticks.ToUtc(r.TsTicks), r.Value)).ToList();
    }

    public async Task<IReadOnlyList<StoredReading>> FindAsync(ReadingFilter filter, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var query = db.Readings.AsNoTracking();
        if (filter.DeviceId is { } deviceId)
        {
            query = query.Where(r => r.DeviceId == deviceId);
        }

        if (filter.Metric is { } metric)
        {
            query = query.Where(r => r.Metric == metric);
        }

        if (filter.Status is { } status)
        {
            query = query.Where(r => r.Status == (int)status);
        }

        if (filter.From is { } from)
        {
            var fromTicks = Ticks.From(from);
            query = query.Where(r => r.TsTicks >= fromTicks);
        }

        if (filter.To is { } to)
        {
            var toTicks = Ticks.From(to);
            query = query.Where(r => r.TsTicks < toTicks);
        }

        var rows = await query
            .OrderBy(r => r.DeviceId).ThenBy(r => r.Metric).ThenBy(r => r.TsTicks).ThenBy(r => r.Seq)
            .Take(filter.Limit)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var violations = await LoadViolationsAsync(rows, cancellationToken).ConfigureAwait(false);

        return rows.Select(r => new StoredReading(
                new SensorReading(new ReadingKey(r.DeviceId, r.Metric, Ticks.ToUtc(r.TsTicks), r.Seq), r.Value, r.SourceLine),
                r.Status is { } s ? (ReadingStatus)s : null,
                violations.TryGetValue((r.DeviceId, r.Metric, r.TsTicks, r.Seq), out var list) ? list : []))
            .ToList();
    }

    /// <summary>Violation reasons of the unacceptable rows, one query per series spanning the rows' time range.</summary>
    private async Task<Dictionary<(string, string, long, long), List<StoredViolation>>> LoadViolationsAsync(
        List<ReadingRow> rows, CancellationToken cancellationToken)
    {
        var result = new Dictionary<(string, string, long, long), List<StoredViolation>>();

        foreach (var series in rows.Where(r => r.Status == (int)ReadingStatus.Unacceptable).GroupBy(r => (r.DeviceId, r.Metric)))
        {
            var (deviceId, metric) = series.Key;
            long first = series.Min(r => r.TsTicks), last = series.Max(r => r.TsTicks);

            var evaluations = await db.RuleEvaluations.AsNoTracking()
                .Where(e => e.DeviceId == deviceId && e.Metric == metric && e.Violated && e.TsTicks >= first && e.TsTicks <= last)
                .OrderBy(e => e.RuleId)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            foreach (var e in evaluations)
            {
                var key = (e.DeviceId, e.Metric, e.TsTicks, e.Seq);
                if (!result.TryGetValue(key, out var list))
                {
                    result[key] = list = [];
                }

                list.Add(new StoredViolation(e.RuleId, e.Reason ?? string.Empty));
            }
        }

        return result;
    }
}

public sealed class EfAlertQueries(SensorRulesDbContext db) : IAlertQueries
{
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
        return rows.Select(EfAlertStore.ToAlert).ToList();
    }
}
