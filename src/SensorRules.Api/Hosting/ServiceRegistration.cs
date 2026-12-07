using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using SensorRules.Application.Ingestion;
using SensorRules.Application.Processing;
using SensorRules.Application.Queries;
using SensorRules.Application.Rules;
using SensorRules.Domain.Alerting;
using SensorRules.Domain.Evaluation;
using SensorRules.Domain.Ingestion;
using SensorRules.Domain.Rules.Operators;
using SensorRules.Infrastructure;

namespace SensorRules.Api.Hosting;

/// <summary>The composition root: the only place that knows every layer.</summary>
internal static class ServiceRegistration
{
    public static IServiceCollection AddSensorRules(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<SensorRulesOptions>()
            .Bind(configuration.GetSection(SensorRulesOptions.Section))
            .Validate(o => o.Alerting.CooldownSeconds >= 0, "SensorRules:Alerting:CooldownSeconds must not be negative.")
            .Validate(o => o.Validation.MetricLimits.Values.All(l => l.Min <= l.Max), "SensorRules:Validation:MetricLimits: Min must not exceed Max.")
            .Validate(o => !string.IsNullOrWhiteSpace(o.DatabasePath), "SensorRules:DatabasePath is required.")
            .ValidateOnStart();

        // Domain and application services are stateless; the rule set is loaded per run, not at startup.
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(_ => new OperatorRegistry(BuiltInOperators.Create()));
        services.AddSingleton<RuleSetLoader>();
        services.AddSingleton(provider => new ReadingValidator(Options(provider).Validation.ToMetricLimits()));
        services.AddSingleton<IngestionPipeline>();
        services.AddSingleton<RuleEngine>();
        services.AddSingleton(provider => new AlertCooldownPolicy(TimeSpan.FromSeconds(Options(provider).Alerting.CooldownSeconds)));

        services.AddSqlitePersistence(provider => ConnectionString(Options(provider).DatabasePath));
        services.AddScoped<ProcessReadingsHandler>();
        services.AddScoped<GetAggregatesHandler>();
        return services;
    }

    private static SensorRulesOptions Options(IServiceProvider provider) =>
        provider.GetRequiredService<IOptions<SensorRulesOptions>>().Value;

    private static string ConnectionString(string databasePath)
    {
        var fullPath = Path.GetFullPath(databasePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        return new SqliteConnectionStringBuilder { DataSource = fullPath }.ToString();
    }
}
