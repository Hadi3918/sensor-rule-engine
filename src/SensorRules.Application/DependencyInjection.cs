using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using SensorRules.Application.Abstractions.Messaging;
using SensorRules.Application.Common;
using SensorRules.Application.Messaging;
using SensorRules.Application.Services.Ingestion;
using SensorRules.Application.Services.Processing;
using SensorRules.Application.Services.Rules;
using SensorRules.Domain.Alerting;
using SensorRules.Domain.Evaluation;
using SensorRules.Domain.Ingestion;
using SensorRules.Domain.Rules.Operators;

namespace SensorRules.Application;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the dispatcher, every command and query handler in this assembly, the application services and
    /// the domain services they use. Repositories and external sources come from the Infrastructure layer.
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddOptions<ProcessingOptions>();
        services.TryAddSingleton(TimeProvider.System);

        // Domain services are stateless; the rule set itself is loaded per run, not at startup.
        services.AddSingleton(_ => new OperatorRegistry(BuiltInOperators.Create()));
        services.AddSingleton<RuleEngine>();
        services.AddSingleton(provider => new ReadingValidator(Options(provider).Validation.ToMetricLimits()));
        services.AddSingleton(provider => new AlertCooldownPolicy(TimeSpan.FromSeconds(Options(provider).Alerting.CooldownSeconds)));

        // Application services; the processing service uses scoped repositories.
        services.AddSingleton<RuleSetService>();
        services.AddSingleton<IngestionService>();
        services.AddScoped<ReadingProcessingService>();

        services.AddScoped<IDispatcher, Dispatcher>();
        AddHandlers(services);
        return services;
    }

    private static void AddHandlers(IServiceCollection services)
    {
        var handlerInterfaces = new[] { typeof(ICommandHandler<,>), typeof(IQueryHandler<,>) };
        var handlers = typeof(DependencyInjection).Assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false })
            .SelectMany(type => type.GetInterfaces()
                .Where(i => i.IsGenericType && handlerInterfaces.Contains(i.GetGenericTypeDefinition()))
                .Select(i => (Service: i, Implementation: type)));

        foreach (var (service, implementation) in handlers)
        {
            services.AddScoped(service, implementation);
        }
    }

    private static ProcessingOptions Options(IServiceProvider provider) =>
        provider.GetRequiredService<IOptions<ProcessingOptions>>().Value;
}