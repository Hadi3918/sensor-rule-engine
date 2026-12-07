namespace SensorRules.Infrastructure.Persistence;

// Persistence models are kept apart from domain types so the domain stays free of storage concerns.
// Timestamps are stored as UTC ticks (INTEGER): SQLite has no native date type, and EF Core cannot
// translate ordering or range comparisons on DateTimeOffset for SQLite; ticks sort and compare exactly.

internal sealed class ReadingRow
{
    public required string DeviceId { get; init; }

    public required string Metric { get; init; }

    public long TsTicks { get; init; }

    public long Seq { get; init; }

    public double Value { get; init; }

    /// <summary><see cref="Domain.Evaluation.ReadingStatus"/>; <c>null</c> only inside a run, before classification.</summary>
    public int? Status { get; set; }

    public int SourceLine { get; init; }

    public Guid FirstSeenRunId { get; init; }
}

internal sealed class RuleEvaluationRow
{
    public required string DeviceId { get; init; }

    public required string Metric { get; init; }

    public long TsTicks { get; init; }

    public long Seq { get; init; }

    public required string RuleId { get; init; }

    public bool Violated { get; init; }

    public string? Reason { get; init; }
}

internal sealed class AlertRow
{
    public required string AlertId { get; init; }

    public required string RuleId { get; set; }

    public required string DeviceId { get; set; }

    public required string Metric { get; set; }

    public long StartTicks { get; set; }

    public long EndTicks { get; set; }

    public bool IsOpen { get; set; }

    public double Peak { get; set; }

    public long PeakTicks { get; set; }

    public int EpisodeCount { get; set; }

    public long RaisedAtTicks { get; set; }
}

internal sealed class ProcessingRunRow
{
    public long Id { get; init; }

    public Guid RunId { get; init; }

    public long StartedAtTicks { get; init; }

    public long CompletedAtTicks { get; init; }

    public required string Source { get; init; }

    public required string RulesetFingerprint { get; init; }

    public int NewReadings { get; init; }

    public int AlertsRaised { get; init; }
}

internal static class Ticks
{
    public static long From(DateTimeOffset value) => value.UtcTicks;

    public static DateTimeOffset ToUtc(long ticks) => new(ticks, TimeSpan.Zero);
}
