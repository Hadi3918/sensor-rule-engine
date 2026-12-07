using System.Globalization;
using System.Text;
using SensorRules.Application.Services.Processing;

namespace SensorRules.Application.Commands.ProcessReadings;

/// <param name="Label">What is counted. Top-level labels use the wording of the task's report list.</param>
/// <param name="Value">The count (with any qualifier).</param>
/// <param name="IsDetail">A breakdown of the line above it.</param>
public sealed record ReportLine(string Label, string Value, bool IsDetail = false);

public sealed record ReportSection(string Title, IReadOnlyList<ReportLine> Lines);

/// <summary>
/// The end-of-run report. Built from a <see cref="ProcessingOutcome"/>, so every number is a count of what the
/// run actually did. Kept separate from rendering so the same content can go to the console, logs or tests.
/// </summary>
public sealed class ProcessingReport
{
    private const int LabelWidth = 46;

    private ProcessingReport(Guid runId, string source, IReadOnlyList<ReportSection> sections, string? note)
    {
        RunId = runId;
        Source = source;
        Sections = sections;
        Note = note;
    }

    public Guid RunId { get; }

    public string Source { get; }

    public IReadOnlyList<ReportSection> Sections { get; }

    /// <summary>Explains an unusual run, e.g. an idempotent re-run that evaluated nothing.</summary>
    public string? Note { get; }

    public static ProcessingReport From(ProcessingOutcome outcome, string source)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        var ingestion = outcome.Ingestion;

        var input = new List<ReportLine>
        {
            new("Total lines read", N(ingestion.TotalLines)),
            new("Parsed readings", N(ingestion.ParsedRecords)),
            new("Invalid records rejected", N(ingestion.TotalRejected)),
        };
        input.AddRange(ingestion.RejectionsByReason
            .OrderByDescending(r => r.Value).ThenBy(r => r.Key.ToString(), StringComparer.Ordinal)
            .Select(r => new ReportLine(r.Key.ToString(), N(r.Value), IsDetail: true)));
        input.Add(new("Duplicates removed", N(ingestion.DuplicatesRemoved)));
        input.Add(new("with a conflicting value (first kept)", N(ingestion.ConflictingDuplicates), IsDetail: true));
        if (ingestion.BlankLines > 0)
        {
            input.Add(new("Blank lines skipped", N(ingestion.BlankLines)));
        }

        input.Add(new("Stored readings", $"{N(outcome.NewReadingsStored)} new"));
        input.Add(new("already stored by an earlier run", N(outcome.AlreadyStored), IsDetail: true));

        var rules = new List<ReportLine>
        {
            new("Rules loaded", $"{N(outcome.Rules.Loaded)} ({N(outcome.Rules.Enabled)} enabled, {N(outcome.Rules.Disabled)} disabled)"),
            new("Rules rejected", N(outcome.Rules.Rejected)),
        };

        var evaluation = new List<ReportLine>
        {
            new("Series evaluated", $"{N(outcome.SeriesEvaluated)}{(outcome.FullReevaluation ? " (rules changed: full re-evaluation)" : string.Empty)}"),
            new("Rule evaluations performed", N(outcome.RuleEvaluations)),
            new("Acceptable readings", N(outcome.AcceptableEvaluated)),
            new("Unacceptable readings", N(outcome.UnacceptableEvaluated)),
            new("Rule violations", N(outcome.RuleViolations)),
            new("Sustained episodes", $"{N(outcome.EpisodesDetected)} ({N(outcome.QualifyingEpisodes)} long enough to violate)"),
        };

        var alerts = new List<ReportLine>
        {
            new("Alerts generated", N(outcome.Alerts.Raised.Count)),
            new("episodes merged by cooldown", N(outcome.Alerts.Raised.Sum(a => a.SuppressedEpisodes)), IsDetail: true),
            new("Alerts updated", N(outcome.Alerts.Updated.Count)),
            new("Alerts removed", N(outcome.Alerts.Removed)),
        };

        var totals = new List<ReportLine>
        {
            new("Readings", $"{N(outcome.ReadingTotals.Stored)} ({N(outcome.ReadingTotals.Acceptable)} acceptable, {N(outcome.ReadingTotals.Unacceptable)} unacceptable)"),
            new("Alerts", N(outcome.StoredAlerts)),
        };

        var note = outcome.SeriesEvaluated == 0 && outcome.NewReadingsStored == 0 && ingestion.ParsedRecords > 0
            ? "No new readings and unchanged rules: nothing was re-evaluated (idempotent re-run). Storage totals are unchanged."
            : null;

        return new ProcessingReport(
            outcome.RunId,
            source,
            [
                new("Input", input),
                new("Rules", rules),
                new("Evaluation (this run)", evaluation),
                new("Alerts (this run)", alerts),
                new("Storage totals", totals),
            ],
            note);
    }

    /// <summary>Looks up a top-level value by label, e.g. <c>"Total lines read"</c>.</summary>
    public string this[string label] =>
        Sections.SelectMany(s => s.Lines).First(l => !l.IsDetail && l.Label == label).Value;

    public string Render()
    {
        var text = new StringBuilder();
        text.AppendLine(new string('=', LabelWidth + 16));
        text.AppendLine(CultureInfo.InvariantCulture, $" Processing report  run {RunId:D}");
        text.AppendLine(CultureInfo.InvariantCulture, $" Source: {Source}");
        text.AppendLine(new string('=', LabelWidth + 16));

        foreach (var section in Sections)
        {
            text.AppendLine();
            text.AppendLine(section.Title);
            foreach (var line in section.Lines)
            {
                var label = line.IsDetail ? "    " + line.Label : "  " + line.Label;
                text.Append(label).Append(' ').Append('.', Math.Max(2, LabelWidth - label.Length)).Append(' ').AppendLine(line.Value);
            }
        }

        if (Note is not null)
        {
            text.AppendLine().AppendLine("Note: " + Note);
        }

        return text.ToString();
    }

    public override string ToString() => Render();

    private static string N(int value) => value.ToString(CultureInfo.InvariantCulture);
}