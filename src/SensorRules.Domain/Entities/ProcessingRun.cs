using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Entities;

/// <summary>Audit record of one processing run.</summary>
/// <param name="RulesetFingerprint">Hash of the rules and cooldown used; a different value on the next run triggers a full re-evaluation.</param>
public sealed record ProcessingRun(
    Guid RunId,
    DateTimeOffset StartedAt,
    DateTimeOffset CompletedAt,
    string Source,
    string RulesetFingerprint,
    int NewReadings,
    int AlertsRaised) : IEntity<Guid>
{
    public Guid Id => GetId();

    private Guid GetId()
    {
        return RunId;
    }
}