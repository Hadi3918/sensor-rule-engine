using SensorRules.Application.Abstractions.Messaging;
using SensorRules.Application.Common;
using SensorRules.Domain.Aggregation;
using SensorRules.Domain.Repositories;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Application.Queries.GetAggregates;

/// <summary>
/// Validates the request, reads the <b>acceptable</b> readings of the series in <c>[from, to)</c> from the
/// repository and buckets them. Unacceptable readings are excluded by the repository query, so they can never
/// leak into an average. A series with no stored readings gives the same shape: every bucket empty.
/// </summary>
internal sealed class GetAggregatesQueryHandler(IReadingRepository readings)
    : IQueryHandler<GetAggregatesQuery, Result<AggregatesResponse>>
{
    public async Task<Result<AggregatesResponse>> HandleAsync(GetAggregatesQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var validation = new RequestValidation();
        var deviceId = validation.Required("deviceId", query.DeviceId);
        var metric = validation.Required("metric", query.Metric);
        var from = validation.UtcTimestamp("from", query.From, required: true);
        var to = validation.UtcTimestamp("to", query.To, required: true);
        var bucket = validation.Bucket(query.BucketSeconds, query.Bucket);

        if (validation.IsValid)
        {
            foreach (var error in AggregationWindow.Validate(from!.Value, to!.Value, bucket!.Value))
            {
                var parameter = error.Parameter == "bucket" && query.Bucket is null ? "bucketSeconds" : error.Parameter;
                validation.Add(parameter, error.Message);
            }
        }

        if (!validation.IsValid)
        {
            return validation.Invalid<AggregatesResponse>("Invalid aggregation request");
        }

        var window = AggregationWindow.Create(from!.Value, to!.Value, bucket!.Value);
        var series = new SeriesKey(deviceId!, metric!);
        var values = await readings.GetAcceptableValuesAsync(series, window.From, window.To, cancellationToken).ConfigureAwait(false);

        return RequestValidation.Success(new AggregatesResponse(
            series.DeviceId,
            series.Metric,
            window.From.UtcDateTime,
            window.To.UtcDateTime,
            (long)window.Bucket.TotalSeconds,
            BucketAggregator.Aggregate(values, window)
                .Select(b => new BucketResponse(b.BucketStart.UtcDateTime, b.Count, b.Avg, b.Min, b.Max))
                .ToList()));
    }
}