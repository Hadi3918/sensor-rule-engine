namespace SensorRules.Application.Abstractions.Messaging;

/// <summary>A request that only reads state (CQRS read side) and returns <typeparamref name="TResult"/>.</summary>
#pragma warning disable CA1040 // Marker interface: it ties a query to its result type for the dispatcher.
public interface IQuery<TResult>;
#pragma warning restore CA1040

/// <summary>Handles exactly one query type. Handlers are resolved by <see cref="IDispatcher"/>.</summary>
public interface IQueryHandler<in TQuery, TResult>
    where TQuery : IQuery<TResult>
{
    Task<TResult> HandleAsync(TQuery query, CancellationToken cancellationToken = default);
}