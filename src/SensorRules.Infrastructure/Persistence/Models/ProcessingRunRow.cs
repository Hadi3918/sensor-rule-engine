namespace SensorRules.Infrastructure.Persistence.Models;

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