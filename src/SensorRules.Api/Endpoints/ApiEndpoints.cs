using Microsoft.AspNetCore.Mvc;
using SensorRules.Application.Ports;
using SensorRules.Application.Queries;
using SensorRules.Domain.Aggregation;
using SensorRules.Domain.Evaluation;
using SensorRules.Domain.Readings;

namespace SensorRules.Api.Endpoints;

internal static class ApiEndpoints
{
    private const int DefaultReadingsLimit = 100;
    private const int MaxReadingsLimit = 1_000;

    public static IEndpointRouteBuilder MapSensorRulesApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1");

        api.MapGet("/aggregates", GetAggregatesAsync)
            .WithName("GetAggregates")
            .WithSummary("Bucketed count/avg/min/max of acceptable readings over [from, to).");

        api.MapGet("/alerts", GetAlertsAsync)
            .WithName("GetAlerts")
            .WithSummary("Alerts raised by sustained rules, optionally filtered.");

        api.MapGet("/readings", GetReadingsAsync)
            .WithName("GetReadings")
            .WithSummary("Stored readings with their classification and the reasons for any violation.");

        return app;
    }

    /// <summary>
    /// <c>GET /api/v1/aggregates?deviceId=&amp;metric=&amp;from=&amp;to=&amp;bucketSeconds=</c> (or <c>bucket=5m</c>).
    /// Buckets are aligned to <c>from</c>; the last one is truncated at <c>to</c>; empty buckets are returned with
    /// <c>count: 0</c> and null statistics. An unknown series is not an error: it has no acceptable readings.
    /// </summary>
    private static async Task<IResult> GetAggregatesAsync(
        string? deviceId,
        string? metric,
        string? from,
        string? to,
        string? bucketSeconds,
        string? bucket,
        [FromServices] GetAggregatesHandler handler,
        CancellationToken cancellationToken)
    {
        var validation = new QueryValidation();
        var device = validation.Required(nameof(deviceId), deviceId);
        var metricName = validation.Required(nameof(metric), metric);
        var fromTs = validation.UtcTimestamp(nameof(from), from, required: true);
        var toTs = validation.UtcTimestamp(nameof(to), to, required: true);
        var size = validation.Bucket(bucketSeconds, bucket);

        if (validation.IsValid)
        {
            foreach (var error in AggregationWindow.Validate(fromTs!.Value, toTs!.Value, size!.Value))
            {
                validation.Add(error.Parameter == "bucket" ? (bucket is null ? nameof(bucketSeconds) : nameof(bucket)) : error.Parameter, error.Message);
            }
        }

        if (!validation.IsValid)
        {
            return validation.Problem("Invalid aggregation request");
        }

        var window = AggregationWindow.Create(fromTs!.Value, toTs!.Value, size!.Value);
        var result = await handler.HandleAsync(new SeriesKey(device!, metricName!), window, cancellationToken).ConfigureAwait(false);

        return Results.Ok(new AggregatesResponse(
            result.Series.DeviceId,
            result.Series.Metric,
            window.From.UtcDateTime,
            window.To.UtcDateTime,
            (long)window.Bucket.TotalSeconds,
            result.Buckets.Select(b => new BucketResponse(b.BucketStart.UtcDateTime, b.Count, b.Avg, b.Min, b.Max)).ToList()));
    }

    /// <summary><c>GET /api/v1/alerts?deviceId=&amp;metric=&amp;ruleId=</c>, ordered by start time.</summary>
    private static async Task<IResult> GetAlertsAsync(
        string? deviceId,
        string? metric,
        string? ruleId,
        [FromServices] IAlertQueries alerts,
        CancellationToken cancellationToken)
    {
        var filter = new AlertFilter(QueryValidation.Optional(deviceId), QueryValidation.Optional(metric), QueryValidation.Optional(ruleId));
        var found = await alerts.FindAsync(filter, cancellationToken).ConfigureAwait(false);

        return Results.Ok(new AlertsResponse(
            found.Count,
            found.Select(a => new AlertResponse(
                a.Id.Value, a.RuleId.Value, a.Series.DeviceId, a.Series.Metric, a.StartTs.UtcDateTime, a.EndTs.UtcDateTime, a.IsOpen,
                a.Peak, a.PeakTs.UtcDateTime, a.EpisodeCount, a.RaisedAtTs.UtcDateTime)).ToList()));
    }

    /// <summary><c>GET /api/v1/readings?deviceId=&amp;metric=&amp;status=acceptable|unacceptable&amp;from=&amp;to=&amp;limit=</c>.</summary>
    private static async Task<IResult> GetReadingsAsync(
        string? deviceId,
        string? metric,
        string? status,
        string? from,
        string? to,
        string? limit,
        [FromServices] IReadingQueries readings,
        CancellationToken cancellationToken)
    {
        var validation = new QueryValidation();
        ReadingStatus? statusFilter = null;
        if (QueryValidation.Optional(status) is { } statusText)
        {
            if (Enum.TryParse<ReadingStatus>(statusText, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed))
            {
                statusFilter = parsed;
            }
            else
            {
                validation.Add(nameof(status), "'status' must be 'acceptable' or 'unacceptable'.");
            }
        }

        var fromTs = validation.UtcTimestamp(nameof(from), from, required: false);
        var toTs = validation.UtcTimestamp(nameof(to), to, required: false);
        var max = validation.Limit(limit, DefaultReadingsLimit, MaxReadingsLimit);

        if (!validation.IsValid)
        {
            return validation.Problem("Invalid readings request");
        }

        var filter = new ReadingFilter(QueryValidation.Optional(deviceId), QueryValidation.Optional(metric), statusFilter, fromTs, toTs, max);
        var found = await readings.FindAsync(filter, cancellationToken).ConfigureAwait(false);

        return Results.Ok(new ReadingsResponse(
            found.Count,
            max,
            found.Select(r => new ReadingResponse(
                r.Reading.DeviceId,
                r.Reading.Metric,
                r.Reading.Timestamp.UtcDateTime,
                r.Reading.Seq,
                r.Reading.Value,
                r.Status?.ToString().ToLowerInvariant(),
                r.Violations.Select(v => new ViolationResponse(v.RuleId, v.Reason)).ToList())).ToList()));
    }
}

internal sealed record AggregatesResponse(
    string DeviceId, string Metric, DateTime From, DateTime To, long BucketSeconds, IReadOnlyList<BucketResponse> Buckets);

internal sealed record BucketResponse(DateTime BucketStart, int Count, double? Avg, double? Min, double? Max);

internal sealed record AlertsResponse(int Count, IReadOnlyList<AlertResponse> Alerts);

internal sealed record AlertResponse(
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

internal sealed record ReadingsResponse(int Count, int Limit, IReadOnlyList<ReadingResponse> Readings);

internal sealed record ReadingResponse(
    string DeviceId, string Metric, DateTime Ts, long Seq, double Value, string? Status, IReadOnlyList<ViolationResponse> Violations);

internal sealed record ViolationResponse(string RuleId, string Reason);
