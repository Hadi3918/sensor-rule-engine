using SensorRules.Application.Abstractions.Messaging;
using SensorRules.Application.Common;

namespace SensorRules.Application.Queries.GetReadings;

/// <summary>Stored readings with their classification and the reasons for any violation.</summary>
/// <param name="Status"><c>acceptable</c> or <c>unacceptable</c> (case-insensitive).</param>
/// <param name="From">Optional ISO-8601 UTC timestamp, inclusive.</param>
/// <param name="To">Optional ISO-8601 UTC timestamp, exclusive.</param>
/// <param name="Limit">1 to <see cref="GetReadingsQueryHandler.MaxLimit"/>; default <see cref="GetReadingsQueryHandler.DefaultLimit"/>.</param>
public sealed record GetReadingsQuery(
    string? DeviceId = null,
    string? Metric = null,
    string? Status = null,
    string? From = null,
    string? To = null,
    string? Limit = null) : IQuery<Result<ReadingsResponse>>;

public sealed record ReadingsResponse(int Count, int Limit, IReadOnlyList<ReadingResponse> Readings);

public sealed record ReadingResponse(
    string DeviceId, string Metric, DateTime Ts, long Seq, double Value, string? Status, IReadOnlyList<ViolationResponse> Violations);

public sealed record ViolationResponse(string RuleId, string Reason);