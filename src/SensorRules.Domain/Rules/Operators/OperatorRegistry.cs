using System.Diagnostics.CodeAnalysis;
using SensorRules.Domain.Entities;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Rules.Operators;

public static class OperatorNames
{
    public const string GreaterThan = nameof(GreaterThan);
    public const string GreaterThanOrEqual = nameof(GreaterThanOrEqual);
    public const string LessThan = nameof(LessThan);
    public const string LessThanOrEqual = nameof(LessThanOrEqual);
    public const string Equal = nameof(Equal);
    public const string Between = nameof(Between);
    public const string SustainedAbove = nameof(SustainedAbove);
}

/// <summary>
/// Resolves operator names from <c>rules.json</c> to implementations. It is built from whatever
/// operators are registered, so it never needs editing when an operator is added.
/// Names are matched case-insensitively.
/// </summary>
public sealed class OperatorRegistry
{
    private readonly Dictionary<string, IRuleOperator> _byName = new(StringComparer.OrdinalIgnoreCase);

    public OperatorRegistry(IEnumerable<IRuleOperator> operators)
    {
        ArgumentNullException.ThrowIfNull(operators);
        foreach (var op in operators)
        {
            if (!_byName.TryAdd(op.Name, op))
            {
                throw new ArgumentException($"More than one operator is registered as '{op.Name}'.", nameof(operators));
            }
        }
    }

    public IReadOnlyCollection<string> Names => GetNames();

    private IReadOnlyCollection<string> GetNames()
    {
        return _byName.Keys;
    }

    public bool TryGet(string name, [NotNullWhen(true)] out IRuleOperator? op) => _byName.TryGetValue(name, out op);
}

/// <summary>The operators shipped with the engine; the composition root registers each of them.</summary>
public static class BuiltInOperators
{
    public static IReadOnlyList<IRuleOperator> Create() =>
    [
        new GreaterThanOperator(),
        new GreaterThanOrEqualOperator(),
        new LessThanOperator(),
        new LessThanOrEqualOperator(),
        new EqualOperator(),
        new BetweenOperator(),
        new SustainedAboveOperator(),
    ];
}