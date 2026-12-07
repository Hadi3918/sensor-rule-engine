using SensorRules.Domain.Entities;
using SensorRules.Domain.Ingestion;
using SensorRules.Domain.ValueObjects;
using SensorRules.Infrastructure.ExternalServices.Files;

namespace SensorRules.Application.Tests.Ingestion;

public sealed class JsonlLineParserTests
{
    [Fact]
    public void Well_formed_line_yields_a_candidate_with_raw_fields()
    {
        var record = JsonlLineParser.Parse(3, """{"deviceId": "PUMP-01", "metric": "temperature", "ts": "2025-06-01T08:33:00Z", "value": 67.21, "seq": 1199}""");

        var candidate = record.Should().BeOfType<CandidateRecord>().Subject.Candidate;
        candidate.LineNumber.Should().Be(3);
        candidate.DeviceId.Should().Be(RawField.OfString("PUMP-01"));
        candidate.Metric.Should().Be(RawField.OfString("temperature"));
        candidate.Timestamp.Should().Be(RawField.OfString("2025-06-01T08:33:00Z"));
        candidate.Value.Should().Be(RawField.OfNumber("67.21"));
        candidate.Seq.Should().Be(RawField.OfNumber("1199"));
    }

    [Fact]
    public void Null_missing_and_wrongly_typed_fields_keep_their_raw_shape()
    {
        var record = JsonlLineParser.Parse(1, """{"metric": null, "ts": true, "value": "NaN", "seq": [1]}""");

        var candidate = ((CandidateRecord)record).Candidate;
        candidate.DeviceId.Should().Be(RawField.Missing);
        candidate.Metric.Should().Be(RawField.Null);
        candidate.Timestamp.Should().Be(RawField.OfOther("boolean"));
        candidate.Value.Should().Be(RawField.OfString("NaN"));
        candidate.Seq.Should().Be(RawField.OfOther("array"));
    }

    [Theory]
    [InlineData("""{"value": {"v": 1}}""", "object")]
    [InlineData("""{"value": [1]}""", "array")]
    [InlineData("""{"value": false}""", "boolean")]
    public void Structured_values_are_described_by_their_json_kind(string line, string kind) =>
        ((CandidateRecord)JsonlLineParser.Parse(1, line)).Candidate.Value.Should().Be(RawField.OfOther(kind));

    [Theory]
    [InlineData("""{"deviceId": "PUMP-01", "metric": "temperature", "ts": "2025-06-01""")] // truncated, as on line 1201 of the supplied file
    [InlineData("not json")]
    [InlineData("""{"value": NaN}""")]
    [InlineData("[1, 2, 3]")]
    [InlineData("42")]
    public void Unreadable_or_non_object_line_is_malformed(string line)
    {
        var record = JsonlLineParser.Parse(5, line);

        record.Should().BeOfType<MalformedRecord>().Which.LineNumber.Should().Be(5);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t")]
    public void Whitespace_line_is_blank(string line)
    {
        JsonlLineParser.Parse(2, line).Should().BeOfType<BlankRecord>();
    }
}