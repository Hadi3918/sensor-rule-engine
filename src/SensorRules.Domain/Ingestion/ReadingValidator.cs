using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using SensorRules.Domain.Entities;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Ingestion;

public sealed class ReadingValidationResult
{
    private ReadingValidationResult(SensorReading? reading, Rejection? rejection)
    {
        Reading = reading;
        Rejection = rejection;
    }

    public SensorReading? Reading { get; }

    public Rejection? Rejection { get; }

    [MemberNotNullWhen(true, nameof(Reading))]
    [MemberNotNullWhen(false, nameof(Rejection))]
    public bool IsValid => DetermineIsValid();

    private bool DetermineIsValid()
    {
        return Reading is not null;
    }

    public static ReadingValidationResult Valid(SensorReading reading) => new(reading, null);

    public static ReadingValidationResult Invalid(Rejection rejection) => new(null, rejection);
}

/// <summary>
/// Turns a raw <see cref="ReadingCandidate"/> into a <see cref="SensorReading"/> or a <see cref="Rejection"/>.
/// Checks run in field order and stop at the first failure, so each rejected record has exactly one reason.
/// </summary>
public sealed class ReadingValidator(MetricLimits limits)
{
    public ReadingValidationResult Validate(ReadingCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        var line = candidate.LineNumber;

        if (RequireText(candidate.DeviceId, "deviceId", RejectionReason.EmptyDeviceId, line, out var deviceId) is { } r1)
        {
            return ReadingValidationResult.Invalid(r1);
        }

        if (RequireText(candidate.Metric, "metric", RejectionReason.EmptyMetric, line, out var metric) is { } r2)
        {
            return ReadingValidationResult.Invalid(r2);
        }

        if (RequireTimestamp(candidate.Timestamp, line, out var timestamp) is { } r3)
        {
            return ReadingValidationResult.Invalid(r3);
        }

        if (RequireValue(candidate.Value, line, out var value) is { } r4)
        {
            return ReadingValidationResult.Invalid(r4);
        }

        if (RequireSeq(candidate.Seq, line, out var seq) is { } r5)
        {
            return ReadingValidationResult.Invalid(r5);
        }

        if (limits.TryGetRange(metric, out var range) && !range.Contains(value))
        {
            return ReadingValidationResult.Invalid(new Rejection(
                line,
                RejectionReason.OutOfPhysicalRange,
                Invariant($"{metric} value {value} is outside the physical range {range}")));
        }

        var key = new ReadingKey(deviceId, metric, timestamp, seq);
        return ReadingValidationResult.Valid(new SensorReading(key, value, line));
    }

    private static Rejection? RequireText(RawField field, string name, RejectionReason emptyReason, int line, out string text)
    {
        text = string.Empty;
        if (field.IsAbsent)
        {
            return Missing(line, name, field);
        }

        if (field.Kind != RawFieldKind.String)
        {
            return WrongType(line, name, "a string", field);
        }

        text = field.Text!.Trim();
        return text.Length == 0
            ? new Rejection(line, emptyReason, $"{name} is empty")
            : null;
    }

    private static Rejection? RequireTimestamp(RawField field, int line, out DateTimeOffset timestamp)
    {
        timestamp = default;
        if (field.IsAbsent)
        {
            return Missing(line, "ts", field);
        }

        if (field.Kind != RawFieldKind.String)
        {
            return WrongType(line, "ts", "an ISO-8601 UTC string", field);
        }

        return UtcTimestamp.TryParse(field.Text!.Trim(), out timestamp) switch
        {
            null => null,
            RejectionReason.NonUtcTimestamp => new Rejection(line, RejectionReason.NonUtcTimestamp, $"ts {field} is not explicitly UTC (expected 'Z' or '+00:00')"),
            var reason => new Rejection(line, reason.Value, $"ts {field} is not a valid ISO-8601 date-time"),
        };
    }

    private static Rejection? RequireValue(RawField field, int line, out double value)
    {
        value = 0;
        if (field.IsAbsent)
        {
            return Missing(line, "value", field);
        }

        if (field.Kind != RawFieldKind.Number
            || !double.TryParse(field.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
        {
            return WrongType(line, "value", "a number", field);
        }

        return double.IsFinite(value)
            ? null
            : new Rejection(line, RejectionReason.InvalidValue, $"value {field} is not a finite number");
    }

    private static Rejection? RequireSeq(RawField field, int line, out long seq)
    {
        seq = 0;
        if (field.IsAbsent)
        {
            return Missing(line, "seq", field);
        }

        if (field.Kind != RawFieldKind.Number)
        {
            return WrongType(line, "seq", "an integer", field);
        }

        if (!long.TryParse(field.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out seq) || seq < 0)
        {
            return new Rejection(line, RejectionReason.InvalidSeq, $"seq {field} is not a non-negative integer");
        }

        return null;
    }

    private static Rejection Missing(int line, string name, RawField field) =>
        new(line, RejectionReason.MissingField, $"{name} is {(field.Kind == RawFieldKind.Null ? "null" : "missing")}");

    private static Rejection WrongType(int line, string name, string expected, RawField field) =>
        new(line, RejectionReason.InvalidFieldType, $"{name} must be {expected} but was {field}");

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}