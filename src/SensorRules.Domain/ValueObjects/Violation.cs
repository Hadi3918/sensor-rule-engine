using SensorRules.Domain.Entities;

namespace SensorRules.Domain.ValueObjects;

/// <summary>Why a reading violates a rule.</summary>
public sealed record Violation(RuleId RuleId, string RuleName, string OperatorName, double ActualValue, string Reason);