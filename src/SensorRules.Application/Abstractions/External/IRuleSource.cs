using SensorRules.Application.Services.Rules;

namespace SensorRules.Application.Abstractions.External;

/// <summary>Supplies rule definitions (seed data). Rules are data, not an API resource.</summary>
public interface IRuleSource
{
    string Description { get; }

    /// <summary>Reads all definitions in order. One unreadable entry is reported via <see cref="RuleDefinition.FormatError"/>.</summary>
    /// <exception cref="RuleSourceException">The source as a whole is missing or unreadable.</exception>
    Task<IReadOnlyList<RuleDefinition>> LoadAsync(CancellationToken cancellationToken = default);
}

/// <summary>The rule source cannot be read at all. Processing stops: evaluating with no rules would misclassify everything as acceptable.</summary>
public sealed class RuleSourceException : Exception
{
    public RuleSourceException()
    {
    }

    public RuleSourceException(string message)
        : base(message)
    {
    }

    public RuleSourceException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}