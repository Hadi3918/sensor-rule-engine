using System.Globalization;
using SensorRules.Domain.Entities;
using SensorRules.Domain.Ingestion;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Application.Common;

/// <summary>Collects request-parameter errors so a bad request reports every problem at once.</summary>
internal sealed class RequestValidation
{
    private readonly Dictionary<string, List<string>> _errors = new(StringComparer.Ordinal);

    public bool IsValid => DetermineIsValid();

    private bool DetermineIsValid()
    {
        return _errors.Count == 0;
    }

    public void Add(string parameter, string message)
    {
        if (!_errors.TryGetValue(parameter, out var messages))
        {
            _errors[parameter] = messages = [];
        }

        messages.Add(message);
    }

    public string? Required(string parameter, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            Add(parameter, $"'{parameter}' is required.");
            return null;
        }

        return value.Trim();
    }

    public static string? Optional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>An ISO-8601 timestamp that states UTC explicitly, the same rule the input file follows.</summary>
    public DateTimeOffset? UtcTimestamp(string parameter, string? value, bool required)
    {
        var text = required ? Required(parameter, value) : Optional(value);
        if (text is null)
        {
            return null;
        }

        // A '+' in a query string decodes to a space; restore it so "+00:00" is accepted.
        text = text.Replace(' ', '+');
        if (Domain.Ingestion.UtcTimestamp.TryParse(text, out var timestamp) is { } reason)
        {
            Add(parameter, reason == RejectionReason.NonUtcTimestamp
                ? $"'{parameter}' must be in UTC, ending in 'Z' or '+00:00' (e.g. 2025-06-01T08:00:00Z)."
                : $"'{parameter}' is not a valid ISO-8601 timestamp (e.g. 2025-06-01T08:00:00Z).");
            return null;
        }

        return timestamp;
    }

    /// <summary>A whole number of seconds: <c>bucketSeconds=300</c>, or <c>bucket=300</c>, <c>300s</c>, <c>5m</c>, <c>1h</c>, <c>1d</c>.</summary>
    public TimeSpan? Bucket(string? bucketSeconds, string? bucket)
    {
        var seconds = Optional(bucketSeconds);
        var duration = Optional(bucket);

        if (seconds is not null && duration is not null)
        {
            Add("bucket", "Give either 'bucketSeconds' or 'bucket', not both.");
            return null;
        }

        if (seconds is null && duration is null)
        {
            Add("bucketSeconds", "'bucketSeconds' (or 'bucket', e.g. 5m) is required.");
            return null;
        }

        var (parameter, text) = seconds is not null ? ("bucketSeconds", seconds) : ("bucket", duration!);
        var unit = parameter == "bucket" ? char.ToLowerInvariant(text[^1]) : 's';
        var multiplier = unit switch
        {
            's' => 1L,
            'm' => 60L,
            'h' => 3_600L,
            'd' => 86_400L,
            _ when char.IsAsciiDigit(unit) => 1L,
            _ => 0L,
        };
        var number = parameter == "bucketSeconds" || char.IsAsciiDigit(text[^1]) ? text : text[..^1];

        if (multiplier == 0
            || !long.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            || value <= 0
            || value > TimeSpan.MaxValue.TotalSeconds / multiplier)
        {
            Add(parameter, parameter == "bucket"
                ? "'bucket' must be a positive whole number of seconds, optionally with a unit: 300, 300s, 5m, 1h or 1d."
                : "'bucketSeconds' must be a positive whole number of seconds.");
            return null;
        }

        return TimeSpan.FromSeconds(value * multiplier);
    }

    public int Limit(string? value, int defaultLimit, int maxLimit)
    {
        var text = Optional(value);
        if (text is null)
        {
            return defaultLimit;
        }

        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var limit) || limit < 1 || limit > maxLimit)
        {
            Add("limit", $"'limit' must be a whole number from 1 to {maxLimit}.");
            return defaultLimit;
        }

        return limit;
    }

    public Result<T> Invalid<T>(string title) =>
        new(title, _errors.ToDictionary(e => e.Key, e => e.Value.ToArray(), StringComparer.Ordinal));

    public static Result<T> Success<T>(T value) => new(value);
}