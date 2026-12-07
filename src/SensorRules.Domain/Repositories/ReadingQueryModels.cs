using SensorRules.Domain.Entities;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Repositories;

/// <param name="Stored">All stored readings.</param>
/// <param name="Acceptable">Stored readings classified acceptable.</param>
/// <param name="Unacceptable">Stored readings classified unacceptable.</param>
public sealed record ReadingTotals(int Stored, int Acceptable, int Unacceptable);

/// <param name="Limit">Most readings to return.</param>
public sealed record ReadingFilter(
    string? DeviceId = null,
    string? Metric = null,
    ReadingStatus? Status = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    int Limit = 100);

public sealed record StoredViolation(string RuleId, string Reason);

/// <summary>A stored reading together with its stored classification.</summary>
public sealed record StoredReading(SensorReading Reading, ReadingStatus? Status, IReadOnlyList<StoredViolation> Violations);