using SensorRules.Domain.Entities;

namespace SensorRules.Domain.ValueObjects;

public enum ReadingStatus
{
    /// <summary>Satisfies every applicable enabled rule (or no rule applies).</summary>
    Acceptable,

    /// <summary>Violates at least one applicable enabled rule.</summary>
    Unacceptable,
}