using SensorRules.Application.Abstractions.Messaging;

namespace SensorRules.Application.Queries.GetAlerts;

/// <summary>Stored alerts, optionally filtered by device, metric and rule, ordered by start time.</summary>
public sealed record GetAlertsQuery(string? DeviceId = null, string? Metric = null, string? RuleId = null) : IQuery<AlertsResponse>;

public sealed record AlertsResponse(int Count, IReadOnlyList<AlertResponse> Alerts);

public sealed record AlertResponse(
    string Id,
    string RuleId,
    string DeviceId,
    string Metric,
    DateTime StartTs,
    DateTime EndTs,
    bool IsOpen,
    double Peak,
    DateTime PeakTs,
    int EpisodeCount,
    DateTime RaisedAtTs);