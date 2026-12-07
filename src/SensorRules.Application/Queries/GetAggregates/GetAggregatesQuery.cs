using SensorRules.Application.Abstractions.Messaging;
using SensorRules.Application.Common;

namespace SensorRules.Application.Queries.GetAggregates;

/// <summary>
/// Bucketed count/avg/min/max of a series' acceptable readings over <c>[From, To)</c>. Parameters arrive as
/// given by the caller and are validated by the handler, so every host gets the same rules and messages.
/// </summary>
/// <param name="From">ISO-8601 UTC timestamp, inclusive.</param>
/// <param name="To">ISO-8601 UTC timestamp, exclusive.</param>
/// <param name="BucketSeconds">Bucket size in whole seconds; or use <paramref name="Bucket"/>.</param>
/// <param name="Bucket">Bucket size with an optional unit: <c>300</c>, <c>300s</c>, <c>5m</c>, <c>1h</c>, <c>1d</c>.</param>
public sealed record GetAggregatesQuery(
    string? DeviceId,
    string? Metric,
    string? From,
    string? To,
    string? BucketSeconds = null,
    string? Bucket = null) : IQuery<Result<AggregatesResponse>>;

public sealed record AggregatesResponse(
    string DeviceId, string Metric, DateTime From, DateTime To, long BucketSeconds, IReadOnlyList<BucketResponse> Buckets);

/// <summary>One bucket; an empty bucket has <c>Count = 0</c> and null statistics.</summary>
public sealed record BucketResponse(DateTime BucketStart, int Count, double? Avg, double? Min, double? Max);