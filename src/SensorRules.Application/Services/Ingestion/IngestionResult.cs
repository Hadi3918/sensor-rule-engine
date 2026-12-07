using SensorRules.Domain.Entities;
using SensorRules.Domain.Ingestion;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Application.Services.Ingestion;

/// <summary>Counts describing one pass over an input source.</summary>
/// <remarks>
/// Invariants (asserted in tests):
/// <c>TotalLines = BlankLines + MalformedRecords + ParsedRecords</c> and
/// <c>ParsedRecords = InvalidRecords + DuplicatesRemoved + AcceptedReadings</c>.
/// </remarks>
public sealed record IngestionStatistics(
    int TotalLines,
    int BlankLines,
    int ParsedRecords,
    IReadOnlyDictionary<RejectionReason, int> RejectionsByReason,
    int DuplicatesRemoved,
    int ConflictingDuplicates,
    int AcceptedReadings)
{
    /// <summary>Lines that were not a structured record at all.</summary>
    public int MalformedRecords => GetMalformedRecords();

    private int GetMalformedRecords()
    {
        return RejectionsByReason.GetValueOrDefault(RejectionReason.MalformedRecord);
    }

    /// <summary>Parsed records that failed semantic validation.</summary>
    public int InvalidRecords => CalculateInvalidRecords();

    private int CalculateInvalidRecords()
    {
        return TotalRejected - MalformedRecords;
    }

    /// <summary>Malformed plus semantically invalid records ("invalid records rejected" in the report).</summary>
    public int TotalRejected => GetTotalRejected();

    private int GetTotalRejected()
    {
        return RejectionsByReason.Values.Sum();
    }
}

/// <param name="Readings">Valid, de-duplicated readings in input order.</param>
/// <param name="Rejections">Every rejected record with its reason.</param>
/// <param name="Duplicates">Every dropped duplicate together with the kept original.</param>
/// <param name="Statistics">Aggregate counts.</param>
public sealed record IngestionResult(
    IReadOnlyList<SensorReading> Readings,
    IReadOnlyList<Rejection> Rejections,
    IReadOnlyList<DroppedDuplicate> Duplicates,
    IngestionStatistics Statistics);

public sealed record DroppedDuplicate(SensorReading Dropped, SensorReading Kept, DuplicateKind Kind);