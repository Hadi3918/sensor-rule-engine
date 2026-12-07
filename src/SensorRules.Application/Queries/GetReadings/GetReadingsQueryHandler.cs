using SensorRules.Application.Abstractions.Messaging;
using SensorRules.Application.Common;
using SensorRules.Domain.Repositories;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Application.Queries.GetReadings;

internal sealed class GetReadingsQueryHandler(IReadingRepository readings) : IQueryHandler<GetReadingsQuery, Result<ReadingsResponse>>
{
    public const int DefaultLimit = 100;
    public const int MaxLimit = 1_000;

    public async Task<Result<ReadingsResponse>> HandleAsync(GetReadingsQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var validation = new RequestValidation();
        ReadingStatus? status = null;
        if (RequestValidation.Optional(query.Status) is { } statusText)
        {
            if (Enum.TryParse<ReadingStatus>(statusText, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed))
            {
                status = parsed;
            }
            else
            {
                validation.Add("status", "'status' must be 'acceptable' or 'unacceptable'.");
            }
        }

        var from = validation.UtcTimestamp("from", query.From, required: false);
        var to = validation.UtcTimestamp("to", query.To, required: false);
        var limit = validation.Limit(query.Limit, DefaultLimit, MaxLimit);

        if (!validation.IsValid)
        {
            return validation.Invalid<ReadingsResponse>("Invalid readings request");
        }

        var filter = new ReadingFilter(RequestValidation.Optional(query.DeviceId), RequestValidation.Optional(query.Metric), status, from, to, limit);
        var found = await readings.FindAsync(filter, cancellationToken).ConfigureAwait(false);

        return RequestValidation.Success(new ReadingsResponse(
            found.Count,
            limit,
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