using SensorRules.Domain.Entities;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Ingestion;

/// <summary>An unvalidated reading as delivered by an input source.</summary>
public sealed record ReadingCandidate(
    int LineNumber,
    RawField DeviceId,
    RawField Metric,
    RawField Timestamp,
    RawField Value,
    RawField Seq);

/// <summary>One unit of input from a source: a candidate reading, a malformed record, or a blank line.</summary>
public abstract record SourceRecord(int LineNumber);

public sealed record CandidateRecord(ReadingCandidate Candidate) : SourceRecord(Candidate.LineNumber);

/// <summary>The record could not be read as a structured object at all (e.g. truncated JSON).</summary>
public sealed record MalformedRecord(int LineNumber, string Detail) : SourceRecord(LineNumber);

/// <summary>An empty or whitespace-only line. Counted, but neither a reading nor a rejection.</summary>
public sealed record BlankRecord(int LineNumber) : SourceRecord(LineNumber);