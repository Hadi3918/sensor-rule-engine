namespace SensorRules.Infrastructure.Persistence.Models;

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