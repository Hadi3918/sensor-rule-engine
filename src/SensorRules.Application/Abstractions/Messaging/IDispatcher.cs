namespace SensorRules.Application.Abstractions.Messaging;

/// <summary>
/// The single entry point into the application: hosts (HTTP API, command line) send commands and queries
/// here and never call services or repositories directly.
/// </summary>
public interface IDispatcher
{
    Task<TResult> SendAsync<TResult>(ICommand<TResult> command, CancellationToken cancellationToken = default);

    Task<TResult> QueryAsync<TResult>(IQuery<TResult> query, CancellationToken cancellationToken = default);
}