using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SensorRules.Application.Abstractions.External;
using SensorRules.Domain.Repositories;
using SensorRules.Infrastructure.ExternalServices.Files;
using SensorRules.Infrastructure.Persistence;
using SensorRules.Infrastructure.Persistence.Repositories;

namespace SensorRules.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the implementations of the domain repositories (SQLite through EF Core, all scoped to one
    /// DbContext) and of the external services the application talks to (input and rule files).
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.AddOptions<StorageOptions>();
        services.AddDbContext<SensorRulesDbContext>((provider, options) =>
            options.UseSqlite(provider.GetRequiredService<IOptions<StorageOptions>>().Value.ToConnectionString()));

        services.AddScoped<IReadingRepository, ReadingRepository>();
        services.AddScoped<IRuleEvaluationRepository, RuleEvaluationRepository>();
        services.AddScoped<IAlertRepository, AlertRepository>();
        services.AddScoped<IProcessingRunRepository, ProcessingRunRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        services.AddSingleton<IDataSourceFactory, FileDataSourceFactory>();
        return services;
    }

    /// <summary>
    /// Creates the schema if the database does not exist yet. <c>EnsureCreated</c> rather than migrations: the
    /// schema is new and has no deployed versions to migrate from (see README).
    /// </summary>
    public static async Task EnsureDatabaseCreatedAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SensorRulesDbContext>();
        await db.Database.EnsureCreatedAsync(cancellationToken).ConfigureAwait(false);
    }
}