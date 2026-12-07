using SensorRules.Application.Abstractions.Messaging;
using SensorRules.Domain.Repositories;

namespace SensorRules.Application.Queries.GetAlerts;

internal sealed class GetAlertsQueryHandler(IAlertRepository alerts) : IQueryHandler<GetAlertsQuery, AlertsResponse>
{
    public async Task<AlertsResponse> HandleAsync(GetAlertsQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var filter = new AlertFilter(Blank(query.DeviceId), Blank(query.Metric), Blank(query.RuleId));
        var found = await alerts.FindAsync(filter, cancellationToken).ConfigureAwait(false);

        return new AlertsResponse(
            found.Count,
            found.Select(a => new AlertResponse(
                a.Id.Value,
                a.RuleId.Value,
                a.Series.DeviceId,
                a.Series.Metric,
                a.StartTs.UtcDateTime,
                a.EndTs.UtcDateTime,
                a.IsOpen,
                a.Peak,
                a.PeakTs.UtcDateTime,
                a.EpisodeCount,
                a.RaisedAtTs.UtcDateTime)).ToList());
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}