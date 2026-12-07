using Microsoft.EntityFrameworkCore;
using SensorRules.Application.Ports;
using SensorRules.Domain.Evaluation;
using SensorRules.Domain.Readings;

namespace SensorRules.Infrastructure.Persistence;

public sealed class EfReadingStore(SensorRulesDbContext db) : IReadingStore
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
}
