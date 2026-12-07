using Microsoft.Extensions.Logging;
using SensorRules.Application.Abstractions.External;
using SensorRules.Application.Services.Ingestion;
using SensorRules.Application.Services.Rules;
using SensorRules.Domain.Alerting;
using SensorRules.Domain.Entities;
using SensorRules.Domain.Evaluation;
using SensorRules.Domain.Repositories;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Application.Services.Processing;

/// <summary>
/// Processes one input: load rules, ingest, store new readings, re-evaluate the affected series and store
/// their classifications, rule results and alerts — all in one transaction.
/// </summary>
/// <remarks>
/// <para><b>Idempotency.</b> Derived data (statuses, rule results, alerts) is a pure function of a series'
/// stored readings and the rule set, and is replaced as a whole per series. A series is re-evaluated only when
/// this run stored new readings for it, or every series when the rules or cooldown changed. Re-processing the
/// same file therefore stores nothing new and writes nothing; storage keys (natural reading keys, (reading, rule)
/// and deterministic alert ids) are a second line of defence.</para>
/// <para><b>Late arrivals.</b> A reading older than what is already stored simply joins its series, which is then
/// re-evaluated from all of its stored readings; alerts are updated in place rather than duplicated.</para>
/// </remarks>
public sealed partial class ReadingProcessingService(
    RuleSetService ruleLoader,
    IngestionService ingestion,
    RuleEngine engine,
    AlertCooldownPolicy cooldown,
    IReadingRepository readings,
    IRuleEvaluationRepository evaluations,
    IAlertRepository alerts,
    IProcessingRunRepository runs,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<ReadingProcessingService> logger)
{
    private readonly ILogger _logger = logger;

    /// <exception cref="RuleSourceException">The rules cannot be read; nothing is processed or stored.</exception>
    public async Task<ProcessingOutcome> ProcessAsync(IReadingSource source, IRuleSource ruleSource, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(ruleSource);

        var runId = Guid.NewGuid();
        var startedAt = clock.GetUtcNow();

        // Rules first: if they are unusable we stop before touching the input or storage.
        var ruleLoad = ruleLoader.Load(await ruleSource.LoadAsync(cancellationToken).ConfigureAwait(false));
        var ruleSet = ruleLoad.RuleSet;
        var fingerprint = EvaluationFingerprint.Compute(ruleSet, cooldown.Cooldown);

        var ingested = await ingestion.RunAsync(source, cancellationToken).ConfigureAwait(false);

        var tally = new Tally();
        IReadOnlyList<SensorReading> inserted = [];
        var fullReevaluation = false;

        await unitOfWork.ExecuteAsync(
            async ct =>
            {
                inserted = await readings.AddNewAsync(ingested.Readings, runId, ct).ConfigureAwait(false);

                var previous = await runs.GetLastAsync(ct).ConfigureAwait(false);
                fullReevaluation = previous is not null && previous.RulesetFingerprint != fingerprint;
                if (fullReevaluation)
                {
                    LogFullReevaluation(previous!.RunId);
                }

                var affected = fullReevaluation
                    ? await readings.GetSeriesKeysAsync(ct).ConfigureAwait(false)
                    : inserted.Select(r => r.Series).Distinct().OrderBy(s => s.DeviceId, StringComparer.Ordinal).ThenBy(s => s.Metric, StringComparer.Ordinal).ToList();

                foreach (var series in affected)
                {
                    await EvaluateSeriesAsync(series, ruleSet, tally, ct).ConfigureAwait(false);
                }

                await runs.AddAsync(
                    new ProcessingRun(runId, startedAt, clock.GetUtcNow(), source.Description, fingerprint, inserted.Count, tally.Alerts.Raised.Count),
                    ct).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false);

        var totals = await readings.GetTotalsAsync(cancellationToken).ConfigureAwait(false);
        var storedAlerts = await alerts.CountAsync(cancellationToken).ConfigureAwait(false);

        LogRunCompleted(
            runId, source.Description, inserted.Count, ingested.Readings.Count - inserted.Count, ingested.Statistics.TotalRejected,
            ingested.Statistics.DuplicatesRemoved, tally.Series, tally.Unacceptable, tally.Alerts.Raised.Count);

        return new ProcessingOutcome(
            runId,
            ingested.Statistics,
            new RuleLoadSummary(ruleSet.All.Count, ruleSet.Enabled.Count, ruleSet.DisabledCount, ruleLoad.Rejected.Count),
            NewReadingsStored: inserted.Count,
            AlreadyStored: ingested.Readings.Count - inserted.Count,
            fullReevaluation,
            tally.Series,
            tally.Readings,
            tally.Evaluations,
            tally.Acceptable,
            tally.Unacceptable,
            tally.Violations,
            tally.Episodes,
            tally.QualifyingEpisodes,
            tally.Alerts,
            totals,
            storedAlerts);
    }

    private async Task EvaluateSeriesAsync(SeriesKey series, Domain.Rules.RuleSet ruleSet, Tally tally, CancellationToken ct)
    {
        var stored = await readings.GetSeriesAsync(series, ct).ConfigureAwait(false);
        var result = engine.EvaluateSeries(series, stored, ruleSet);
        var seriesAlerts = cooldown.BuildAlerts(result.Episodes);

        await readings.SetStatusesAsync(series, result.Readings, ct).ConfigureAwait(false);
        await evaluations.ReplaceForSeriesAsync(series, result.Evaluations, ct).ConfigureAwait(false);
        var changes = await alerts.ReplaceForSeriesAsync(series, seriesAlerts, ct).ConfigureAwait(false);

        foreach (var episode in result.Episodes)
        {
            if (episode.Qualifies)
            {
                LogQualifyingEpisode(episode.RuleId.Value, series, episode.StartTs, episode.EndTs, episode.Duration.TotalSeconds, episode.Peak);
            }
            else
            {
                LogShortEpisode(episode.RuleId.Value, series, episode.StartTs, episode.Duration.TotalSeconds, episode.RequiredDuration.TotalSeconds);
            }
        }

        foreach (var alert in changes.Raised)
        {
            LogAlertRaised(alert.Id.Value, alert.RuleId.Value, series, alert.StartTs, alert.EndTs, alert.Peak, alert.SuppressedEpisodes);
        }

        foreach (var alert in changes.Updated)
        {
            LogAlertUpdated(alert.Id.Value, alert.RuleId.Value, series, alert.StartTs, alert.EndTs, alert.EpisodeCount);
        }

        if (changes.Removed > 0)
        {
            LogAlertsRemoved(changes.Removed, series);
        }

        tally.Add(result, changes);
    }

    [LoggerMessage(EventId = 3001, Level = LogLevel.Information, Message = "Rules or cooldown changed since run {PreviousRunId}; re-evaluating every stored series")]
    private partial void LogFullReevaluation(Guid previousRunId);

    [LoggerMessage(
        EventId = 3002,
        Level = LogLevel.Information,
        Message = "Sustained episode for rule {RuleId} on {Series}: {StartTs:O} to {EndTs:O} ({DurationSeconds}s, peak {Peak})")]
    private partial void LogQualifyingEpisode(string ruleId, SeriesKey series, DateTimeOffset startTs, DateTimeOffset endTs, double durationSeconds, double peak);

    [LoggerMessage(
        EventId = 3003,
        Level = LogLevel.Debug,
        Message = "Short episode for rule {RuleId} on {Series} at {StartTs:O}: {DurationSeconds}s < {RequiredSeconds}s, no violation")]
    private partial void LogShortEpisode(string ruleId, SeriesKey series, DateTimeOffset startTs, double durationSeconds, double requiredSeconds);

    [LoggerMessage(
        EventId = 3004,
        Level = LogLevel.Warning,
        Message = "ALERT {AlertId} raised for rule {RuleId} on {Series}: {StartTs:O} to {EndTs:O}, peak {Peak}, {Suppressed} later episode(s) suppressed by cooldown")]
    private partial void LogAlertRaised(string alertId, string ruleId, SeriesKey series, DateTimeOffset startTs, DateTimeOffset endTs, double peak, int suppressed);

    [LoggerMessage(
        EventId = 3005,
        Level = LogLevel.Information,
        Message = "Alert {AlertId} for rule {RuleId} on {Series} updated: {StartTs:O} to {EndTs:O}, {EpisodeCount} episode(s)")]
    private partial void LogAlertUpdated(string alertId, string ruleId, SeriesKey series, DateTimeOffset startTs, DateTimeOffset endTs, int episodeCount);

    [LoggerMessage(EventId = 3006, Level = LogLevel.Information, Message = "{Count} stored alert(s) on {Series} no longer apply and were removed")]
    private partial void LogAlertsRemoved(int count, SeriesKey series);

    [LoggerMessage(
        EventId = 3000,
        Level = LogLevel.Information,
        Message = "Run {RunId} on {Source} completed: {NewReadings} new readings, {AlreadyStored} already stored, {Rejected} rejected, "
            + "{Duplicates} duplicates, {Series} series evaluated, {Unacceptable} unacceptable, {AlertsRaised} alerts raised")]
    private partial void LogRunCompleted(
        Guid runId, string source, int newReadings, int alreadyStored, int rejected, int duplicates, int series, int unacceptable, int alertsRaised);

    private sealed class Tally
    {
        public int Series { get; private set; }

        public int Readings { get; private set; }

        public int Evaluations { get; private set; }

        public int Acceptable { get; private set; }

        public int Unacceptable { get; private set; }

        public int Violations { get; private set; }

        public int Episodes { get; private set; }

        public int QualifyingEpisodes { get; private set; }

        public AlertChanges Alerts { get; private set; } = AlertChanges.None;

        public void Add(SeriesResult result, AlertChanges changes)
        {
            Series++;
            Readings += result.Readings.Count;
            Evaluations += result.Evaluations.Count;
            Acceptable += result.AcceptableCount;
            Unacceptable += result.UnacceptableCount;
            Violations += result.ViolationCount;
            Episodes += result.Episodes.Count;
            QualifyingEpisodes += result.Episodes.Count(e => e.Qualifies);
            Alerts = Alerts.Combine(changes);
        }
    }
}