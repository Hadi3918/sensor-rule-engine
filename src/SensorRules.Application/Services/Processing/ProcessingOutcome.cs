using SensorRules.Application.Abstractions.External;
using SensorRules.Application.Services.Ingestion;
using SensorRules.Domain.Entities;
using SensorRules.Domain.Repositories;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Application.Services.Processing;

/// <param name="Loaded">Rules bound to an operator (enabled and disabled).</param>
/// <param name="Enabled">Rules that are evaluated.</param>
/// <param name="Disabled">Loaded rules that are not evaluated.</param>
/// <param name="Rejected">Definitions that failed validation.</param>
public sealed record RuleLoadSummary(int Loaded, int Enabled, int Disabled, int Rejected);

/// <summary>Everything one processing run did, for the report and for tests.</summary>
/// <param name="RunId">Identifier of the run.</param>
/// <param name="Ingestion">Line, rejection and duplicate counts for the input.</param>
/// <param name="Rules">Rule loading counts.</param>
/// <param name="NewReadingsStored">Valid, unique readings stored by this run.</param>
/// <param name="AlreadyStored">Valid, unique readings that an earlier run had already stored (re-processing).</param>
/// <param name="FullReevaluation">Rules or cooldown changed since the last run, so every stored series was re-evaluated.</param>
/// <param name="SeriesEvaluated">Series (device + metric) evaluated by this run.</param>
/// <param name="ReadingsEvaluated">Readings classified by this run (all readings of each evaluated series).</param>
/// <param name="RuleEvaluations">(reading, applicable rule) pairs evaluated.</param>
/// <param name="AcceptableEvaluated">Readings classified acceptable by this run.</param>
/// <param name="UnacceptableEvaluated">Readings classified unacceptable by this run.</param>
/// <param name="RuleViolations">Violations found; a reading can violate several rules.</param>
/// <param name="EpisodesDetected">Sustained episodes found, qualifying or not.</param>
/// <param name="QualifyingEpisodes">Episodes long enough to violate their rule.</param>
/// <param name="Alerts">How stored alerts changed.</param>
/// <param name="ReadingTotals">Stored readings by classification after the run.</param>
/// <param name="StoredAlerts">Alerts stored after the run.</param>
public sealed record ProcessingOutcome(
    Guid RunId,
    IngestionStatistics Ingestion,
    RuleLoadSummary Rules,
    int NewReadingsStored,
    int AlreadyStored,
    bool FullReevaluation,
    int SeriesEvaluated,
    int ReadingsEvaluated,
    int RuleEvaluations,
    int AcceptableEvaluated,
    int UnacceptableEvaluated,
    int RuleViolations,
    int EpisodesDetected,
    int QualifyingEpisodes,
    AlertChanges Alerts,
    ReadingTotals ReadingTotals,
    int StoredAlerts);