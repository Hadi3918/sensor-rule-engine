using SensorRules.Domain.Entities;
using SensorRules.Domain.Ingestion;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Application.Abstractions.External;

/// <summary>
/// A source of raw input records. Implementations only handle the wire format (e.g. JSON Lines);
/// all validation happens in the domain, so adding a new source never duplicates business rules.
/// </summary>
public interface IReadingSource
{
    /// <summary>Human-readable description used in logs, e.g. the file path.</summary>
    string Description { get; }

    /// <summary>Streams records in source order, one per input line; never throws for bad records.</summary>
    IAsyncEnumerable<SourceRecord> ReadAsync(CancellationToken cancellationToken = default);
}