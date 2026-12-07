using SensorRules.Domain.Entities;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Evaluation;

/// <summary>Indexes into an ordered series delimiting one run of readings that satisfy a condition.</summary>
/// <param name="First">Index of the first reading in the run.</param>
/// <param name="Last">Index of the last reading in the run.</param>
/// <param name="Closing">Index of the reading that ended the run, or <c>null</c> when the series ended first.</param>
public readonly record struct ConditionRun(int First, int Last, int? Closing)
{
    public int Length => CalculateLength();

    private int CalculateLength()
    {
        return Last - First + 1;
    }
}

/// <summary>
/// Single linear scan that splits an ordered series into maximal runs where a condition holds.
/// Shared by sustained operators (above, and any future below/outside variants).
/// </summary>
public static class ConditionRuns
{
    /// <remarks>
    /// A time gap between readings does not end a run: only a reading that fails the condition does.
    /// Readings with equal timestamps are taken in seq order, so a tie is resolved deterministically.
    /// </remarks>
    public static IReadOnlyList<ConditionRun> Find(IReadOnlyList<SensorReading> orderedSeries, Func<double, bool> holds)
    {
        ArgumentNullException.ThrowIfNull(orderedSeries);
        ArgumentNullException.ThrowIfNull(holds);
        EnsureOrdered(orderedSeries);

        var runs = new List<ConditionRun>();
        int? start = null;

        for (var i = 0; i < orderedSeries.Count; i++)
        {
            var inside = holds(orderedSeries[i].Value);
            if (inside && start is null)
            {
                start = i;
            }
            else if (!inside && start is { } first)
            {
                runs.Add(new ConditionRun(first, i - 1, i));
                start = null;
            }
        }

        if (start is { } openFirst)
        {
            runs.Add(new ConditionRun(openFirst, orderedSeries.Count - 1, null));
        }

        return runs;
    }

    /// <summary>Guards the operator contract; an unordered series would silently produce wrong episodes.</summary>
    public static void EnsureOrdered(IReadOnlyList<SensorReading> series)
    {
        ArgumentNullException.ThrowIfNull(series);
        for (var i = 1; i < series.Count; i++)
        {
            if (SeriesOrder.Compare(series[i - 1], series[i]) > 0)
            {
                throw new ArgumentException(
                    $"Series must be ordered by (ts, seq); {series[i - 1].Key} precedes {series[i].Key}.", nameof(series));
            }

            if (series[i].Series != series[0].Series)
            {
                throw new ArgumentException($"Series mixes {series[0].Series} and {series[i].Series}.", nameof(series));
            }
        }
    }
}

/// <summary>Event-time order within a series: timestamp, then seq to break ties.</summary>
public static class SeriesOrder
{
    public static int Compare(SensorReading x, SensorReading y)
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        var byTime = x.Timestamp.CompareTo(y.Timestamp);
        return byTime != 0 ? byTime : x.Seq.CompareTo(y.Seq);
    }

    public static List<SensorReading> Sort(IEnumerable<SensorReading> readings)
    {
        var list = readings.ToList();
        list.Sort(Compare);
        return list;
    }
}