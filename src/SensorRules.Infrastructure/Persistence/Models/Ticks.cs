namespace SensorRules.Infrastructure.Persistence.Models;

// Persistence models are kept apart from domain types so the domain stays free of storage concerns.
// Timestamps are stored as UTC ticks (INTEGER): SQLite has no native date type, and EF Core cannot
// translate ordering or range comparisons on DateTimeOffset for SQLite; ticks sort and compare exactly.
internal static class Ticks
{
    public static long From(DateTimeOffset value) => value.UtcTicks;

    public static DateTimeOffset ToUtc(long ticks) => new(ticks, TimeSpan.Zero);
}