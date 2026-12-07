using SensorRules.Application.Abstractions.Messaging;

namespace SensorRules.Application.Commands.ProcessReadings;

/// <summary>Ingest the readings at <paramref name="InputPath"/> and evaluate them with the rules at <paramref name="RulesPath"/>.</summary>
/// <param name="InputPath">Location of the readings (a JSON Lines file); shown as given in the report.</param>
/// <param name="RulesPath">Location of the rule definitions (a JSON file).</param>
public sealed record ProcessReadingsCommand(string InputPath, string RulesPath) : ICommand<ProcessReadingsResult>;

/// <param name="Succeeded">The input was processed and the results stored.</param>
/// <param name="Report">The processing report, when the run completed.</param>
/// <param name="Error">Why the run failed, when it did. Nothing is stored in that case.</param>
public sealed record ProcessReadingsResult(bool Succeeded, ProcessingReport? Report, string? Error)
{
    public static ProcessReadingsResult Completed(ProcessingReport report) => new(true, report, null);

    public static ProcessReadingsResult Failed(string error) => new(false, null, error);
}