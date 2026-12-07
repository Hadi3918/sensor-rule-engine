using SensorRules.Application;
using SensorRules.Application.Common;
using SensorRules.Infrastructure;
using SensorRules.Infrastructure.Persistence;

namespace SensorRules.Api.Hosting;

/// <summary>The composition root: binds configuration and wires the Application and Infrastructure layers.</summary>
internal static class ServiceRegistration
{
    public static IServiceCollection AddSensorRules(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<SensorRulesHostOptions>()
            .Bind(configuration.GetSection(SensorRulesHostOptions.Section))
            .Validate(o => !string.IsNullOrWhiteSpace(o.InputPath), "SensorRules:InputPath is required.")
            .Validate(o => !string.IsNullOrWhiteSpace(o.RulesPath), "SensorRules:RulesPath is required.")
            .ValidateOnStart();

        services.AddOptions<ProcessingOptions>()
            .Bind(configuration.GetSection(ProcessingOptions.Section))
            .Validate(o => o.Alerting.CooldownSeconds >= 0, "SensorRules:Alerting:CooldownSeconds must not be negative.")
            .Validate(o => o.Validation.MetricLimits.Values.All(l => l.Min <= l.Max), "SensorRules:Validation:MetricLimits: Min must not exceed Max.")
            .ValidateOnStart();

        services.AddOptions<StorageOptions>()
            .Bind(configuration.GetSection(StorageOptions.Section))
            .Validate(o => !string.IsNullOrWhiteSpace(o.DatabasePath), "SensorRules:DatabasePath is required.")
            .ValidateOnStart();

        return services.AddApplication().AddInfrastructure();
    }
}