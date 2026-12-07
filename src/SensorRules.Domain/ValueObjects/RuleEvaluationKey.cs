using SensorRules.Domain.Entities;

namespace SensorRules.Domain.ValueObjects;

/// <summary>Identity of one rule result: the reading it judged and the rule that judged it.</summary>
public readonly record struct RuleEvaluationKey(ReadingKey Reading, RuleId RuleId);