using Microsoft.Extensions.Logging;
using SensorRules.Application.Abstractions.External;
using SensorRules.Domain.Entities;
using SensorRules.Domain.Ingestion;
using SensorRules.Domain.Repositories;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Application.Services.Ingestion;

/// <summary>
/// Streams a source through validation and de-duplication. Bad records are counted and logged,
/// never thrown, so one broken line cannot stop processing.
/// Invalid and duplicate records stop here and never reach rule evaluation.
/// </summary>
public sealed partial class IngestionService(ReadingValidator validator, ILogger<IngestionService> logger)
{
    // Explicit field: the .NET 8 logging source generator does not read primary-constructor parameters.
    private readonly ILogger _logger = logger;

    public async Task<IngestionResult> RunAsync(IReadingSource source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        LogStarted(source.Description);

        var deduplicator = new Deduplicator();
        var readings = new List<SensorReading>();
        var rejections = new List<Rejection>();
        var duplicates = new List<DroppedDuplicate>();
        int totalLines = 0, blankLines = 0, parsedRecords = 0;

        await foreach (var record in source.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            totalLines++;
            switch (record)
            {
                case BlankRecord:
                    blankLines++;
                    break;

                case MalformedRecord malformed:
                    Reject(new Rejection(malformed.LineNumber, RejectionReason.MalformedRecord, malformed.Detail));
                    break;

                case CandidateRecord { Candidate: var candidate }:
                    parsedRecords++;
                    var validation = validator.Validate(candidate);
                    if (!validation.IsValid)
                    {
                        Reject(validation.Rejection);
                        break;
                    }

                    var reading = validation.Reading;
                    var check = deduplicator.Register(reading);
                    if (!check.IsDuplicate)
                    {
                        readings.Add(reading);
                        break;
                    }

                    duplicates.Add(new DroppedDuplicate(reading, check.Original!, check.Kind));
                    if (check.Kind == DuplicateKind.Conflicting)
                    {
                        LogConflictingDuplicate(reading.SourceLine, reading.Key, reading.Value, check.Original!.SourceLine, check.Original.Value);
                    }
                    else
                    {
                        LogDuplicate(reading.SourceLine, reading.Key, check.Original!.SourceLine);
                    }

                    break;

                default:
                    throw new InvalidOperationException($"Unsupported source record type {record.GetType().Name}.");
            }
        }

        var statistics = new IngestionStatistics(
            totalLines,
            blankLines,
            parsedRecords,
            rejections.GroupBy(r => r.Reason).ToDictionary(g => g.Key, g => g.Count()),
            duplicates.Count,
            duplicates.Count(d => d.Kind == DuplicateKind.Conflicting),
            readings.Count);

        LogFinished(source.Description, totalLines, readings.Count, statistics.TotalRejected, duplicates.Count);
        return new IngestionResult(readings, rejections, duplicates, statistics);

        void Reject(Rejection rejection)
        {
            rejections.Add(rejection);
            LogRejected(rejection.LineNumber, rejection.Reason, rejection.Detail);
        }
    }

    [LoggerMessage(EventId = 1000, Level = LogLevel.Information, Message = "Ingesting readings from {Source}")]
    private partial void LogStarted(string source);

    [LoggerMessage(EventId = 1001, Level = LogLevel.Warning, Message = "Rejected line {LineNumber}: {Reason} - {Detail}")]
    private partial void LogRejected(int lineNumber, RejectionReason reason, string detail);

    [LoggerMessage(EventId = 1002, Level = LogLevel.Debug, Message = "Duplicate at line {LineNumber} dropped: {Key} first seen at line {OriginalLine}")]
    private partial void LogDuplicate(int lineNumber, ReadingKey key, int originalLine);

    [LoggerMessage(
        EventId = 1003,
        Level = LogLevel.Warning,
        Message = "Conflicting duplicate at line {LineNumber}: {Key} has value {Value} but the kept first occurrence (line {OriginalLine}) has {OriginalValue}")]
    private partial void LogConflictingDuplicate(int lineNumber, ReadingKey key, double value, int originalLine, double originalValue);

    [LoggerMessage(
        EventId = 1004,
        Level = LogLevel.Information,
        Message = "Ingested {Source}: {TotalLines} lines, {Accepted} accepted, {Rejected} rejected, {Duplicates} duplicates removed")]
    private partial void LogFinished(string source, int totalLines, int accepted, int rejected, int duplicates);
}