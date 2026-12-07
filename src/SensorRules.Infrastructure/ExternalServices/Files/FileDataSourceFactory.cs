using SensorRules.Application.Abstractions.External;

namespace SensorRules.Infrastructure.ExternalServices.Files;

/// <summary>Inputs are local files: readings as JSON Lines, rules as a JSON document.</summary>
public sealed class FileDataSourceFactory : IDataSourceFactory
{
    public IReadingSource OpenReadings(string location) => new JsonlFileReadingSource(location);

    public IRuleSource OpenRules(string location) => new JsonFileRuleSource(location);
}