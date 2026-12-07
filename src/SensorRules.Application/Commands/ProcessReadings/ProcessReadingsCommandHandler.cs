using SensorRules.Application.Abstractions.External;
using SensorRules.Application.Abstractions.Messaging;
using SensorRules.Application.Services.Processing;

namespace SensorRules.Application.Commands.ProcessReadings;

/// <summary>
/// Opens the external sources, runs <see cref="ReadingProcessingService"/> and turns the outcome into a report.
/// Unreadable input or rules are an expected failure, returned as a result rather than thrown.
/// </summary>
internal sealed class ProcessReadingsCommandHandler(IDataSourceFactory sources, ReadingProcessingService processing)
    : ICommandHandler<ProcessReadingsCommand, ProcessReadingsResult>
{
    public async Task<ProcessReadingsResult> HandleAsync(ProcessReadingsCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        try
        {
            var outcome = await processing
                .ProcessAsync(sources.OpenReadings(command.InputPath), sources.OpenRules(command.RulesPath), cancellationToken)
                .ConfigureAwait(false);
            return ProcessReadingsResult.Completed(ProcessingReport.From(outcome, command.InputPath));
        }
        catch (RuleSourceException ex)
        {
            return ProcessReadingsResult.Failed(ex.Message);
        }
        catch (ReadingSourceException ex)
        {
            return ProcessReadingsResult.Failed(ex.Message);
        }
        catch (IOException ex)
        {
            return ProcessReadingsResult.Failed($"Could not read the input: {ex.Message}");
        }
    }
}