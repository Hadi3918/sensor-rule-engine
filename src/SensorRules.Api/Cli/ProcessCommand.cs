using Microsoft.Extensions.Options;
using SensorRules.Api.Hosting;
using SensorRules.Application.Ports;
using SensorRules.Application.Processing;
using SensorRules.Infrastructure.Ingestion;
using SensorRules.Infrastructure.Rules;

namespace SensorRules.Api.Cli;

/// <param name="ExitCode">0 when the input was processed, 1 when it could not be.</param>
/// <param name="Report">The rendered processing report, when the run completed.</param>
/// <param name="Error">Why the run failed.</param>
internal sealed record ProcessResult(int ExitCode, ProcessingReport? Report, string? Error);

/// <summary>Processes the configured input once with the configured rules.</summary>
internal static class ProcessCommand
{
    public const int Succeeded = 0;
    public const int Failed = 1;
    public const int InvalidUsage = 2;

    public static async Task<ProcessResult> RunAsync(IServiceProvider services, CancellationToken cancellationToken = default)
    {
        var options = services.GetRequiredService<IOptions<SensorRulesOptions>>().Value;
        var inputPath = Path.GetFullPath(options.InputPath);
        var rulesPath = Path.GetFullPath(options.RulesPath);

        if (!File.Exists(inputPath))
        {
            return new ProcessResult(Failed, null, $"Input file not found: {inputPath}");
        }

        await using var scope = services.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ProcessReadingsHandler>();

        try
        {
            var outcome = await handler
                .ProcessAsync(new JsonlFileReadingSource(inputPath), new JsonFileRuleSource(rulesPath), cancellationToken)
                .ConfigureAwait(false);
            return new ProcessResult(Succeeded, ProcessingReport.From(outcome, options.InputPath), null);
        }
        catch (RuleSourceException ex)
        {
            return new ProcessResult(Failed, null, ex.Message);
        }
        catch (IOException ex)
        {
            return new ProcessResult(Failed, null, $"Could not read the input: {ex.Message}");
        }
    }
}
