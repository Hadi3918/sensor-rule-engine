using SensorRules.Domain.Entities;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Ingestion;

/// <summary>Why an input record was rejected before rule evaluation. Rejections are never rule violations.</summary>
public enum RejectionReason
{
    /// <summary>Not a structured record (invalid JSON, or not a JSON object).</summary>
    MalformedRecord,

    /// <summary>A required field is absent or <c>null</c>.</summary>
    MissingField,

    /// <summary>A field has the wrong type, e.g. <c>"value": "NaN"</c>.</summary>
    InvalidFieldType,

    EmptyDeviceId,
    EmptyMetric,

    /// <summary>The value is a number but not finite (overflows to ±Infinity).</summary>
    InvalidValue,

    /// <summary><c>seq</c> is not a non-negative integer.</summary>
    InvalidSeq,

    /// <summary><c>ts</c> is not a valid ISO-8601 date-time (e.g. <c>2025-06-31</c>).</summary>
    InvalidTimestamp,

    /// <summary><c>ts</c> does not state UTC explicitly (<c>Z</c> or <c>+00:00</c>).</summary>
    NonUtcTimestamp,

    /// <summary>The value is physically impossible for the metric (e.g. sentinel <c>-9999</c>).</summary>
    OutOfPhysicalRange,
}

public sealed record Rejection(int LineNumber, RejectionReason Reason, string Detail);