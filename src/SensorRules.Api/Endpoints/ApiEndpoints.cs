using SensorRules.Application.Abstractions.Messaging;
using SensorRules.Application.Common;
using SensorRules.Application.Queries.GetAggregates;
using SensorRules.Application.Queries.GetAlerts;
using SensorRules.Application.Queries.GetReadings;

namespace SensorRules.Api.Endpoints;

/// <summary>
/// HTTP adapter only: each endpoint turns its query string into an Application query, dispatches it and maps the
/// result to a response. Validation, filtering and the response shapes all live in the Application layer.
/// </summary>
internal static class ApiEndpoints
{
    public static IEndpointRouteBuilder MapSensorRulesApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1");

        api.MapGet("/aggregates", GetAggregatesAsync)
            .WithName("GetAggregates")
            .WithSummary("Bucketed count/avg/min/max of acceptable readings over [from, to).")
            .Produces<AggregatesResponse>()
            .ProducesValidationProblem();

        api.MapGet("/alerts", GetAlertsAsync)
            .WithName("GetAlerts")
            .WithSummary("Alerts raised by sustained rules, optionally filtered.")
            .Produces<AlertsResponse>();

        api.MapGet("/readings", GetReadingsAsync)
            .WithName("GetReadings")
            .WithSummary("Stored readings with their classification and the reasons for any violation.")
            .Produces<ReadingsResponse>()
            .ProducesValidationProblem();

        return app;
    }

    /// <summary><c>GET /api/v1/aggregates?deviceId=&amp;metric=&amp;from=&amp;to=&amp;bucketSeconds=</c> (or <c>bucket=5m</c>).</summary>
    private static async Task<IResult> GetAggregatesAsync(
        string? deviceId, string? metric, string? from, string? to, string? bucketSeconds, string? bucket,
        IDispatcher dispatcher, CancellationToken cancellationToken) =>
        ToHttp(await dispatcher
            .QueryAsync(new GetAggregatesQuery(deviceId, metric, from, to, bucketSeconds, bucket), cancellationToken)
            .ConfigureAwait(false));

    /// <summary><c>GET /api/v1/alerts?deviceId=&amp;metric=&amp;ruleId=</c>, ordered by start time.</summary>
    private static async Task<IResult> GetAlertsAsync(
        string? deviceId, string? metric, string? ruleId,
        IDispatcher dispatcher, CancellationToken cancellationToken) =>
        Results.Ok(await dispatcher
            .QueryAsync(new GetAlertsQuery(deviceId, metric, ruleId), cancellationToken)
            .ConfigureAwait(false));

    /// <summary><c>GET /api/v1/readings?deviceId=&amp;metric=&amp;status=acceptable|unacceptable&amp;from=&amp;to=&amp;limit=</c>.</summary>
    private static async Task<IResult> GetReadingsAsync(
        string? deviceId, string? metric, string? status, string? from, string? to, string? limit,
        IDispatcher dispatcher, CancellationToken cancellationToken) =>
        ToHttp(await dispatcher
            .QueryAsync(new GetReadingsQuery(deviceId, metric, status, from, to, limit), cancellationToken)
            .ConfigureAwait(false));

    private static IResult ToHttp<T>(Result<T> result) =>
        result.IsSuccess
            ? Results.Ok(result.Value)
            : Results.ValidationProblem(result.Errors.ToDictionary(), title: result.ErrorTitle);
}