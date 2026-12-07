namespace SensorRules.Api.Hosting;

/// <summary>
/// What the host processes, bound from the <c>SensorRules</c> configuration section. Relative paths are resolved
/// from the working directory. Processing settings (<c>Alerting</c>, <c>Validation</c>) belong to the Application
/// layer and storage settings (<c>DatabasePath</c>) to the Infrastructure layer; they share the section.
/// </summary>
internal sealed class SensorRulesHostOptions
{
    public const string Section = "SensorRules";

    public string InputPath { get; set; } = "data/readings.jsonl";

    public string RulesPath { get; set; } = "data/rules.json";

    /// <summary>Process <see cref="InputPath"/> once before the API starts serving.</summary>
    public bool RunOnStartup { get; set; }
}