using Microsoft.EntityFrameworkCore;
using SensorRules.Application.Abstractions.External;
using SensorRules.Domain.Aggregation;
using SensorRules.Domain.Entities;
using SensorRules.Domain.Evaluation;
using SensorRules.Domain.Repositories;
using SensorRules.Domain.ValueObjects;
using SensorRules.Infrastructure.Persistence.Models;

namespace SensorRules.Infrastructure.Persistence.Repositories;

public sealed class ReadingRepository(SensorRulesDbContext db) : IReadingRepository
{
    public async Task<IReadOnlyList<SensorReading>> AddNewAsync(
        IReadOnlyCollection<SensorReading> readings, Guid runId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(readings);
        var inserted = new List<SensorReading>();

        foreach (var series in readings.GroupBy(r => r.Series))
        {
            // One query per series: the stored keys of that series. Cheaper and simpler than a composite IN.
            var stored = await db.Readings.AsNoTracking()
                .Where(r => r.DeviceId == series.Key.DeviceId && r.Metric == series.Key.Metric)
                .Select(r => new { r.TsTicks, r.Seq })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            var keys = stored.Select(k => (k.TsTicks, k.Seq)).ToHashSet();

            foreach (var reading in series)
            {
                if (keys.Add((Ticks.From(reading.Timestamp), reading.Seq)))
                {
                    db.Readings.Add(ToRow(reading, runId));
                    inserted.Add(reading);
                }
            }
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        db.ChangeTracker.Clear();
        return inserted;
    }

    public async Task<IReadOnlyList<SeriesKey>> GetSeriesKeysAsync(CancellationToken cancellationToken = default)
    {
        var keys = await db.Readings.AsNoTracking()
            .Select(r => new { r.DeviceId, r.Metric })
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return keys
            .Select(k => new SeriesKey(k.DeviceId, k.Metric))
            .OrderBy(k => k.DeviceId, StringComparer.Ordinal)
            .ThenBy(k => k.Metric, StringComparer.Ordinal)
            .ToList();
    }

    public async Task<IReadOnlyList<SensorReading>> GetSeriesAsync(SeriesKey series, CancellationToken cancellationToken = default)
    {
        var rows = await db.Readings.AsNoTracking()
            .Where(r => r.DeviceId == series.DeviceId && r.Metric == series.Metric)
            .OrderBy(r => r.TsTicks).ThenBy(r => r.Seq)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows
            .Select(r => new SensorReading(new ReadingKey(r.DeviceId, r.Metric, Ticks.ToUtc(r.TsTicks), r.Seq), r.Value, r.SourceLine))
            .ToList();
    }

    public async Task SetStatusesAsync(
        SeriesKey series, IReadOnlyCollection<ClassifiedReading> classified, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(classified);
        var statusByKey = classified.ToDictionary(
            c => (Ticks.From(c.Reading.Timestamp), c.Reading.Seq),
            c => (int)c.Status);

        var rows = await db.Readings
            .Where(r => r.DeviceId == series.DeviceId && r.Metric == series.Metric)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        foreach (var row in rows)
        {
            row.Status = statusByKey.TryGetValue((row.TsTicks, row.Seq), out var status) ? status : null;
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        db.ChangeTracker.Clear();
    }

    public async Task<ReadingTotals> GetTotalsAsync(CancellationToken cancellationToken = default)
    {
        var counts = await db.Readings.AsNoTracking()
            .GroupBy(r => r.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        int CountOf(ReadingStatus status) => counts.Where(c => c.Status == (int)status).Sum(c => c.Count);

        return new ReadingTotals(counts.Sum(c => c.Count), CountOf(ReadingStatus.Acceptable), CountOf(ReadingStatus.Unacceptable));
    }

    private static ReadingRow ToRow(SensorReading reading, Guid runId) => new()
    {
        DeviceId = reading.DeviceId,
        Metric = reading.Metric,
        TsTicks = Ticks.From(reading.Timestamp),
        Seq = reading.Seq,
        Value = reading.Value,
        SourceLine = reading.SourceLine,
        FirstSeenRunId = runId,
    };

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