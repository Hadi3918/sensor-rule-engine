namespace SensorRules.Application.Abstractions.Messaging;

/// <summary>A request that changes state (CQRS write side) and returns <typeparamref name="TResult"/>.</summary>
#pragma warning disable CA1040 // Marker interface: it ties a command to its result type for the dispatcher.
public interface ICommand<TResult>;
#pragma warning restore CA1040

/// <summary>Handles exactly one command type. Handlers are resolved by <see cref="IDispatcher"/>.</summary>
public interface ICommandHandler<in TCommand, TResult>
    where TCommand : ICommand<TResult>
{
    Task<TResult> HandleAsync(TCommand command, CancellationToken cancellationToken = default);
}