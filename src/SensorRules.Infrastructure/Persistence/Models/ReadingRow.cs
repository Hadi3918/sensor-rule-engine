namespace SensorRules.Infrastructure.Persistence.Models;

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

    /// <summary><see cref="Domain.ValueObjects.ReadingStatus"/>; <c>null</c> only inside a run, before classification.</summary>
    public int? Status { get; set; }

    public int SourceLine { get; init; }

    public Guid FirstSeenRunId { get; init; }
}