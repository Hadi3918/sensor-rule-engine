namespace SensorRules.Application.Abstractions.External;

/// <summary>
/// A rule exactly as written in the seed data, before validation. Every field is optional here;
/// <see cref="RuleSetService"/> decides what is required.
/// </summary>
public sealed record RuleDefinition
{
    public string? Id { get; init; }

    public string? Name { get; init; }

    public bool? Enabled { get; init; }

    public string? Metric { get; init; }

    public string? DeviceId { get; init; }

    public string? Operator { get; init; }

    public double? Threshold { get; init; }

    public double? Min { get; init; }

    public double? Max { get; init; }

    public double? DurationSeconds { get; init; }

    public double? Tolerance { get; init; }

    /// <summary>Set by a source when this entry could not be read at all (e.g. a field of the wrong type).</summary>
    public string? FormatError { get; init; }
}