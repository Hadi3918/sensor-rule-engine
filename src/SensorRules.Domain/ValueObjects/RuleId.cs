using SensorRules.Domain.Entities;

namespace SensorRules.Domain.ValueObjects;

public readonly record struct RuleId(string Value)
{
    public override string ToString() => Value;
}