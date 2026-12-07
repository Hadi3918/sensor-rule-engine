using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using SensorRules.Application.Abstractions.Messaging;

namespace SensorRules.Application.Messaging;

/// <summary>
/// Resolves the one handler registered for a command or query from the current scope and invokes it.
/// A small typed invoker per request type is created once and cached, so dispatch needs no reflection
/// after the first call.
/// </summary>
internal sealed class Dispatcher(IServiceProvider services) : IDispatcher
{
    private static readonly ConcurrentDictionary<Type, object> CommandInvokers = new();
    private static readonly ConcurrentDictionary<Type, object> QueryInvokers = new();

    public Task<TResult> SendAsync<TResult>(ICommand<TResult> command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var invoker = (Invoker<TResult>)CommandInvokers.GetOrAdd(
            command.GetType(),
            static type => Activator.CreateInstance(typeof(CommandInvoker<,>).MakeGenericType(type, typeof(TResult)))!);
        return invoker.InvokeAsync(command, services, cancellationToken);
    }

    public Task<TResult> QueryAsync<TResult>(IQuery<TResult> query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var invoker = (Invoker<TResult>)QueryInvokers.GetOrAdd(
            query.GetType(),
            static type => Activator.CreateInstance(typeof(QueryInvoker<,>).MakeGenericType(type, typeof(TResult)))!);
        return invoker.InvokeAsync(query, services, cancellationToken);
    }

    private abstract class Invoker<TResult>
    {
        public abstract Task<TResult> InvokeAsync(object request, IServiceProvider services, CancellationToken cancellationToken);
    }

#pragma warning disable CA1812 // Instantiated through Activator for each request type.
    private sealed class CommandInvoker<TCommand, TResult> : Invoker<TResult>
        where TCommand : ICommand<TResult>
    {
        public override Task<TResult> InvokeAsync(object request, IServiceProvider services, CancellationToken cancellationToken) =>
            services.GetRequiredService<ICommandHandler<TCommand, TResult>>().HandleAsync((TCommand)request, cancellationToken);
    }

    private sealed class QueryInvoker<TQuery, TResult> : Invoker<TResult>
        where TQuery : IQuery<TResult>
    {
        public override Task<TResult> InvokeAsync(object request, IServiceProvider services, CancellationToken cancellationToken) =>
            services.GetRequiredService<IQueryHandler<TQuery, TResult>>().HandleAsync((TQuery)request, cancellationToken);
    }
#pragma warning restore CA1812
}