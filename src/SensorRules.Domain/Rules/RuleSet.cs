using SensorRules.Domain.Entities;
using SensorRules.Domain.Rules.Operators;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Rules;

/// <summary>A rule paired with the operator that evaluates it. Only definitions the operator accepted are bound.</summary>
public sealed record BoundRule(Rule Rule, IRuleOperator Operator)
{
    public RuleId Id => GetId();

    private RuleId GetId()
    {
        return Rule.Id;
    }
}

/// <summary>The loaded, validated rules. Immutable for the duration of a processing run.</summary>
public sealed class RuleSet
{
    public RuleSet(IEnumerable<BoundRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        All = rules.ToList();

        var duplicate = All.GroupBy(r => r.Id).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
        {
            throw new ArgumentException($"Rule id '{duplicate.Key}' is used more than once.", nameof(rules));
        }

        Enabled = All.Where(r => r.Rule.Enabled).ToList();
    }

    public static RuleSet Empty { get; } = new([]);

    public IReadOnlyList<BoundRule> All { get; }

    public IReadOnlyList<BoundRule> Enabled { get; }

    public int DisabledCount => CalculateDisabledCount();

    private int CalculateDisabledCount()
    {
        return All.Count - Enabled.Count;
    }

    /// <summary>Enabled rules that apply to <paramref name="series"/>, in seed-file order.</summary>
    public IReadOnlyList<BoundRule> ApplicableTo(SeriesKey series) =>
        Enabled.Where(r => r.Rule.AppliesTo(series)).ToList();
}