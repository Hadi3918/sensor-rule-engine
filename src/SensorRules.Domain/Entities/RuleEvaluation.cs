using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Entities;

/// <summary>The outcome of evaluating one rule against one reading.</summary>
public sealed record RuleEvaluation(ReadingKey Reading, RuleId RuleId, Violation? Violation) : IEntity<RuleEvaluationKey>
{
    public RuleEvaluationKey Id => new(Reading, RuleId);

    public bool Violated => Violation is not null;
}