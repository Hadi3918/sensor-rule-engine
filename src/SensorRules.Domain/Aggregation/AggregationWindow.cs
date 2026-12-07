using SensorRules.Domain.Entities;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Aggregation;

/// <summary>A problem with requested window parameters, naming the parameter at fault.</summary>
public sealed record WindowError(string Parameter, string Message);

/// <summary>
/// The half-open time range <c>[From, To)</c> cut into equal buckets aligned to <see cref="From"/>:
/// bucket <c>k</c> covers <c>[From + k·Bucket, From + (k+1)·Bucket)</c>. When the range is not a whole
/// number of buckets the last bucket is truncated at <see cref="To"/>.
/// </summary>
public sealed record AggregationWindow
{
    /// <summary>Upper bound on buckets per request, so one request cannot ask for an unbounded response.</summary>
    public const int MaxBuckets = 10_000;

    private AggregationWindow(DateTimeOffset from, DateTimeOffset to, TimeSpan bucket)
    {
        From = from;
        To = to;
        Bucket = bucket;
        BucketCount = (int)((to - from).Ticks / bucket.Ticks) + ((to - from).Ticks % bucket.Ticks == 0 ? 0 : 1);
    }

    public DateTimeOffset From { get; }

    public DateTimeOffset To { get; }

    public TimeSpan Bucket { get; }

    public int BucketCount { get; }

    /// <summary>Every problem with the parameters; empty when a window can be created.</summary>
    public static IReadOnlyList<WindowError> Validate(DateTimeOffset from, DateTimeOffset to, TimeSpan bucket)
    {
        var errors = new List<WindowError>();
        if (bucket <= TimeSpan.Zero)
        {
            errors.Add(new("bucket", "The bucket size must be positive."));
        }

        if (from >= to)
        {
            errors.Add(new("to", "'to' must be later than 'from'."));
        }

        if (errors.Count == 0)
        {
            var buckets = Math.Ceiling((double)(to - from).Ticks / bucket.Ticks);
            if (buckets > MaxBuckets)
            {
                errors.Add(new("bucket", $"The range would produce {buckets:0} buckets; at most {MaxBuckets} are allowed. Use a larger bucket or a shorter range."));
            }
        }

        return errors;
    }

    /// <exception cref="ArgumentException">The parameters are invalid; see <see cref="Validate"/>.</exception>
    public static AggregationWindow Create(DateTimeOffset from, DateTimeOffset to, TimeSpan bucket)
    {
        var errors = Validate(from, to, bucket);
        if (errors.Count > 0)
        {
            throw new ArgumentException(errors[0].Message, errors[0].Parameter);
        }

        return new AggregationWindow(from.ToUniversalTime(), to.ToUniversalTime(), bucket);
    }

    public DateTimeOffset BucketStart(int index) => From + (Bucket * index);

    /// <summary>The bucket containing <paramref name="timestamp"/>, or <c>null</c> when it is outside <c>[From, To)</c>.</summary>
    public int? BucketOf(DateTimeOffset timestamp) =>
        timestamp < From || timestamp >= To ? null : (int)((timestamp - From).Ticks / Bucket.Ticks);
}