using Microsoft.Extensions.Options;
using SensorRules.Api.Hosting;
using SensorRules.Application.Abstractions.Messaging;
using SensorRules.Application.Commands.ProcessReadings;

namespace SensorRules.Api.Cli;

/// <summary>Sends one <see cref="ProcessReadingsCommand"/> for the configured input and rules.</summary>
internal static class ProcessCommand
{
    public const int Succeeded = 0;
    public const int Failed = 1;
    public const int InvalidUsage = 2;

    public static async Task<ProcessReadingsResult> RunAsync(IServiceProvider services, CancellationToken cancellationToken = default)
    {
        var options = services.GetRequiredService<IOptions<SensorRulesHostOptions>>().Value;

        await using var scope = services.CreateAsyncScope();
        var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();
        return await dispatcher
            .SendAsync(new ProcessReadingsCommand(options.InputPath, options.RulesPath), cancellationToken)
            .ConfigureAwait(false);
    }

    public static int ExitCode(ProcessReadingsResult result) => result.Succeeded ? Succeeded : Failed;
}