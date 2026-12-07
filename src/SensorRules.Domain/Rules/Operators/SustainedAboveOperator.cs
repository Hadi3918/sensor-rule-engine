using System.Globalization;
using SensorRules.Domain.Entities;
using SensorRules.Domain.Evaluation;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Rules.Operators;

/// <summary>
/// Violated when the value stays strictly above <c>threshold</c> for at least <c>durationSeconds</c>
/// of event time. Evaluation is batch (sort then scan): the series is ordered by <c>(ts, seq)</c> and
/// scanned once, so out-of-order input has no effect on the outcome.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>An episode starts at the first reading above the threshold and ends at the first reading back
/// at or below it (<c>endTs</c>), or at the end of the observed data (open episode).</item>
/// <item>Its duration runs from the first to the last reading above the threshold.</item>
/// <item>Every reading of a qualifying episode violates the rule — including the early ones, since the
/// condition is a property of the whole episode. Readings of shorter episodes do not.</item>
/// </list>
/// </remarks>
public sealed class SustainedAboveOperator : ISeriesOperator
{
    public string Name => GetName();

    private string GetName()
    {
        return OperatorNames.SustainedAbove;
    }

    public IReadOnlyList<string> ValidateDefinition(RuleParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        var errors = new List<string>();
        ParameterChecks.RequireFinite(errors, parameters.Threshold, "threshold");
        ParameterChecks.RequireFinite(errors, parameters.DurationSeconds, "durationSeconds");

        if (parameters.DurationSeconds is { } duration && double.IsFinite(duration) && duration <= 0)
        {
            errors.Add("'durationSeconds' must be greater than zero");
        }

        return errors;
    }

    public string DescribeCondition(RuleParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        var (threshold, duration) = Read(parameters);
        return $"value > {ParameterChecks.Format(threshold)} for at least {Seconds(duration)}";
    }

    public SeriesEvaluation Evaluate(Rule rule, IReadOnlyList<SensorReading> orderedSeries)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(orderedSeries);
        if (orderedSeries.Count == 0)
        {
            return SeriesEvaluation.Empty;
        }

        var (threshold, required) = Read(rule.Parameters);
        var episodes = new List<SustainedEpisode>();
        var violations = new Dictionary<ReadingKey, string>();

        foreach (var run in ConditionRuns.Find(orderedSeries, value => value > threshold))
        {
            var episode = ToEpisode(rule, orderedSeries, run, required);
            episodes.Add(episode);

            if (!episode.Qualifies)
            {
                continue;
            }

            var reason =
                $"{rule.Metric} stayed above {ParameterChecks.Format(threshold)} for {Seconds(episode.Duration)} "
                + $"({Timestamp(episode.StartTs)} to {Timestamp(episode.LastViolatingTs)}, peak {ParameterChecks.Format(episode.Peak)}), "
                + $"reaching the {Seconds(required)} limit of '{rule.Name}'";

            for (var i = run.First; i <= run.Last; i++)
            {
                violations[orderedSeries[i].Key] = reason;
            }
        }

        return new SeriesEvaluation(violations, episodes);
    }

    private static SustainedEpisode ToEpisode(Rule rule, IReadOnlyList<SensorReading> series, ConditionRun run, TimeSpan required)
    {
        var peak = series[run.First];
        for (var i = run.First + 1; i <= run.Last; i++)
        {
            if (series[i].Value > peak.Value)
            {
                peak = series[i];
            }
        }

        var endTs = run.Closing is { } closing ? series[closing].Timestamp : series[^1].Timestamp;

        return new SustainedEpisode(
            rule.Id,
            series[run.First].Series,
            series[run.First].Timestamp,
            series[run.Last].Timestamp,
            endTs,
            IsOpen: run.Closing is null,
            peak.Value,
            peak.Timestamp,
            run.Length,
            required);
    }

    private (double Threshold, TimeSpan Duration) Read(RuleParameters parameters) => (
        ParameterChecks.Required(parameters.Threshold, "threshold", Name),
        TimeSpan.FromSeconds(ParameterChecks.Required(parameters.DurationSeconds, "durationSeconds", Name)));

    private static string Seconds(TimeSpan duration) =>
        duration.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture) + "s";

    private static string Timestamp(DateTimeOffset value) =>
        value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", CultureInfo.InvariantCulture);
}