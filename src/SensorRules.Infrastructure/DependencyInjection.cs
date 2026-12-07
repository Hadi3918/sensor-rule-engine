using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SensorRules.Application.Ports;
using SensorRules.Infrastructure.Persistence;

namespace SensorRules.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registers the SQLite stores, queries and unit of work, all scoped to one DbContext.</summary>
    public static IServiceCollection AddSqlitePersistence(this IServiceCollection services, Func<IServiceProvider, string> connectionString)
    {
        ArgumentNullException.ThrowIfNull(connectionString);

        services.AddDbContext<SensorRulesDbContext>((provider, options) => options.UseSqlite(connectionString(provider)));
        services.AddScoped<IReadingStore, EfReadingStore>();
        services.AddScoped<IEvaluationStore, EfEvaluationStore>();
        services.AddScoped<IAlertStore, EfAlertStore>();
        services.AddScoped<IProcessingRunStore, EfProcessingRunStore>();
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped<IReadingQueries, EfReadingQueries>();
        services.AddScoped<IAlertQueries, EfAlertQueries>();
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
