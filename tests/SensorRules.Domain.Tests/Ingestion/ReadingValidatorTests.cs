using SensorRules.Domain.Entities;
using SensorRules.Domain.Ingestion;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Tests.Ingestion;

public sealed class ReadingValidatorTests
{
    private readonly ReadingValidator _validator = new(Candidates.DefaultLimits);

    [Fact]
    public void Valid_candidate_becomes_a_reading_with_a_UTC_key()
    {
        var result = _validator.Validate(Candidates.Valid(line: 7));

        result.IsValid.Should().BeTrue();
        result.Reading!.DeviceId.Should().Be("PUMP-01");
        result.Reading.Metric.Should().Be("temperature");
        result.Reading.Timestamp.Should().Be(new DateTimeOffset(2025, 6, 1, 8, 33, 0, TimeSpan.Zero));
        result.Reading.Timestamp.Offset.Should().Be(TimeSpan.Zero);
        result.Reading.Value.Should().Be(67.21);
        result.Reading.Seq.Should().Be(1199);
        result.Reading.SourceLine.Should().Be(7);
    }

    [Fact]
    public void Device_and_metric_are_trimmed()
    {
        var candidate = Candidates.Valid() with
        {
            DeviceId = RawField.OfString("  PUMP-01 "),
            Metric = RawField.OfString(" temperature"),
        };

        var result = _validator.Validate(candidate);

        result.Reading!.DeviceId.Should().Be("PUMP-01");
        result.Reading.Metric.Should().Be("temperature");
    }

    // Each case mirrors a bad record found in the supplied readings file (see docs/PRD.md §3).
    public static TheoryData<string, ReadingCandidate, RejectionReason> RealWorldInvalidRecords => new()
    {
        { "value null", Candidates.Valid() with { Value = RawField.Null }, RejectionReason.MissingField },
        { "metric null", Candidates.Valid() with { Metric = RawField.Null }, RejectionReason.MissingField },
        { "deviceId missing", Candidates.Valid() with { DeviceId = RawField.Missing }, RejectionReason.MissingField },
        { "deviceId empty", Candidates.Valid() with { DeviceId = RawField.OfString("") }, RejectionReason.EmptyDeviceId },
        { "seq null", Candidates.Valid() with { Seq = RawField.Null }, RejectionReason.MissingField },
        { "value \"NaN\" string", Candidates.Valid() with { Value = RawField.OfString("NaN") }, RejectionReason.InvalidFieldType },
        { "31 June", Candidates.Valid() with { Timestamp = RawField.OfString("2025-06-31T08:04:10Z") }, RejectionReason.InvalidTimestamp },
        { "ts without zone", Candidates.Valid() with { Timestamp = RawField.OfString("2025-06-01T08:00:05") }, RejectionReason.NonUtcTimestamp },
        { "temperature sentinel 1e6", Candidates.Valid() with { Value = RawField.OfNumber("1000000.0") }, RejectionReason.OutOfPhysicalRange },
        {
            "vibration sentinel -9999",
            Candidates.Valid() with { Metric = RawField.OfString("vibration"), Value = RawField.OfNumber("-9999") },
            RejectionReason.OutOfPhysicalRange
        },
        {
            "negative pressure",
            Candidates.Valid() with { Metric = RawField.OfString("pressure"), Value = RawField.OfNumber("-3.2") },
            RejectionReason.OutOfPhysicalRange
        },
    };

    public static TheoryData<string, ReadingCandidate, RejectionReason> OtherInvalidRecords => new()
    {
        { "metric whitespace", Candidates.Valid() with { Metric = RawField.OfString("   ") }, RejectionReason.EmptyMetric },
        { "deviceId number", Candidates.Valid() with { DeviceId = RawField.OfNumber("42") }, RejectionReason.InvalidFieldType },
        { "ts number", Candidates.Valid() with { Timestamp = RawField.OfNumber("1748766780") }, RejectionReason.InvalidFieldType },
        { "ts missing", Candidates.Valid() with { Timestamp = RawField.Missing }, RejectionReason.MissingField },
        { "ts non-zero offset", Candidates.Valid() with { Timestamp = RawField.OfString("2025-06-01T12:03:00+03:30") }, RejectionReason.NonUtcTimestamp },
        { "ts date only", Candidates.Valid() with { Timestamp = RawField.OfString("2025-06-01") }, RejectionReason.NonUtcTimestamp },
        { "ts garbage with Z", Candidates.Valid() with { Timestamp = RawField.OfString("yesterdayZ") }, RejectionReason.InvalidTimestamp },
        { "value boolean", Candidates.Valid() with { Value = RawField.OfOther("boolean") }, RejectionReason.InvalidFieldType },
        { "value overflows to infinity", Candidates.Valid() with { Value = RawField.OfNumber("1e400") }, RejectionReason.InvalidValue },
        { "seq fractional", Candidates.Valid() with { Seq = RawField.OfNumber("12.5") }, RejectionReason.InvalidSeq },
        { "seq negative", Candidates.Valid() with { Seq = RawField.OfNumber("-1") }, RejectionReason.InvalidSeq },
        { "seq string", Candidates.Valid() with { Seq = RawField.OfString("1199") }, RejectionReason.InvalidFieldType },
    };

    [Theory]
    [MemberData(nameof(RealWorldInvalidRecords))]
    [MemberData(nameof(OtherInvalidRecords))]
    public void Invalid_candidate_is_rejected_with_a_specific_reason(string scenario, ReadingCandidate candidate, RejectionReason expected)
    {
        var result = _validator.Validate(candidate);

        result.IsValid.Should().BeFalse(scenario);
        result.Rejection!.Reason.Should().Be(expected, scenario);
        result.Rejection.LineNumber.Should().Be(candidate.LineNumber);
        result.Rejection.Detail.Should().NotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData("2025-06-01T08:33:00+00:00")]
    [InlineData("2025-06-01T08:33:00.000Z")]
    [InlineData("2025-06-01T08:33:00.0000000-00:00")]
    public void Equivalent_UTC_notations_parse_to_the_same_instant(string timestamp)
    {
        var result = _validator.Validate(Candidates.Valid() with { Timestamp = RawField.OfString(timestamp) });

        result.Reading!.Timestamp.Should().Be(new DateTimeOffset(2025, 6, 1, 8, 33, 0, TimeSpan.Zero));
    }

    [Fact]
    public void Fractional_seconds_are_preserved()
    {
        var result = _validator.Validate(Candidates.Valid() with { Timestamp = RawField.OfString("2025-06-01T08:33:00.250Z") });

        result.Reading!.Timestamp.Millisecond.Should().Be(250);
    }

    [Theory]
    [InlineData("vibration", "-1.775")] // ordinary sensor noise in the supplied data
    [InlineData("temperature", "-50")] // inclusive lower bound
    [InlineData("temperature", "200")] // inclusive upper bound
    [InlineData("pressure", "0")]
    public void Plausible_values_are_accepted(string metric, string value)
    {
        var candidate = Candidates.Valid() with { Metric = RawField.OfString(metric), Value = RawField.OfNumber(value) };

        _validator.Validate(candidate).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Metrics_without_configured_limits_are_not_range_checked()
    {
        var candidate = Candidates.Valid() with { Metric = RawField.OfString("humidity"), Value = RawField.OfNumber("-9999") };

        _validator.Validate(candidate).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Without_limits_any_finite_value_is_accepted()
    {
        var validator = new ReadingValidator(MetricLimits.None);

        validator.Validate(Candidates.Valid() with { Value = RawField.OfNumber("1000000") }).IsValid.Should().BeTrue();
    }

    [Fact]
    public void First_failing_field_decides_the_reason()
    {
        var candidate = Candidates.Valid() with { DeviceId = RawField.Missing, Value = RawField.OfString("NaN") };

        _validator.Validate(candidate).Rejection!.Detail.Should().Contain("deviceId");
    }
}