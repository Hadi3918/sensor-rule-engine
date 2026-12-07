using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using SensorRules.Application.Abstractions.External;
using SensorRules.Domain.Entities;
using SensorRules.Domain.Rules;
using SensorRules.Domain.Rules.Operators;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Application.Services.Rules;

/// <param name="Position">1-based position of the definition in the source.</param>
/// <param name="Id">The definition's id, if it had one.</param>
/// <param name="Errors">Every problem found, so the seed file can be fixed in one pass.</param>
public sealed record RejectedRule(int Position, string? Id, IReadOnlyList<string> Errors);

public sealed record RuleLoadResult(RuleSet RuleSet, IReadOnlyList<RejectedRule> Rejected);

/// <summary>
/// Validates rule definitions and binds them to operators. An invalid definition is rejected and
/// logged, while the remaining rules still load: one typo in the seed file should not disable
/// every other rule. (The file being unreadable as a whole is fatal; see <see cref="IRuleSource"/>.)
/// </summary>
public sealed partial class RuleSetService(OperatorRegistry operators, ILogger<RuleSetService> logger)
{
    private readonly ILogger _logger = logger;

    public RuleLoadResult Load(IReadOnlyList<RuleDefinition> definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);

        var bound = new List<BoundRule>();
        var rejected = new List<RejectedRule>();
        var usedIds = new HashSet<RuleId>();

        for (var index = 0; index < definitions.Count; index++)
        {
            var position = index + 1;
            var definition = definitions[index];
            var errors = Validate(definition, out var op);

            var id = ResolveId(definition);
            if (errors.Count == 0 && !usedIds.Add(id))
            {
                errors.Add($"id '{id}' is already used by an earlier rule");
            }

            if (errors.Count > 0)
            {
                rejected.Add(new RejectedRule(position, definition.Id, errors));
                LogRuleRejected(position, definition.Id ?? "<no id>", string.Join("; ", errors));
                continue;
            }

            if (string.IsNullOrWhiteSpace(definition.Id))
            {
                LogIdDerived(position, id.Value);
            }

            bound.Add(new BoundRule(ToRule(definition, id, op!), op!));
        }

        var ruleSet = new RuleSet(bound);
        LogRulesLoaded(ruleSet.All.Count, ruleSet.Enabled.Count, ruleSet.DisabledCount, rejected.Count);
        return new RuleLoadResult(ruleSet, rejected);
    }

    private List<string> Validate(RuleDefinition definition, out IRuleOperator? op)
    {
        op = null;
        var errors = new List<string>();

        if (definition.FormatError is { } formatError)
        {
            errors.Add(formatError);
            return errors;
        }

        if (string.IsNullOrWhiteSpace(definition.Name))
        {
            errors.Add("'name' is required");
        }

        if (string.IsNullOrWhiteSpace(definition.Metric))
        {
            errors.Add("'metric' is required");
        }

        if (string.IsNullOrWhiteSpace(definition.Operator))
        {
            errors.Add("'operator' is required");
        }
        else if (!operators.TryGet(definition.Operator.Trim(), out op))
        {
            errors.Add($"unknown operator '{definition.Operator}' (known: {string.Join(", ", operators.Names.Order(StringComparer.Ordinal))})");
        }
        else
        {
            errors.AddRange(op.ValidateDefinition(ToParameters(definition)));
        }

        return errors;
    }

    private static Rule ToRule(RuleDefinition definition, RuleId id, IRuleOperator op) => new(
        id,
        definition.Name!.Trim(),
        definition.Enabled ?? true,
        definition.Metric!.Trim(),
        string.IsNullOrWhiteSpace(definition.DeviceId) ? null : definition.DeviceId.Trim(),
        op.Name,
        ToParameters(definition));

    private static RuleParameters ToParameters(RuleDefinition definition) => new(
        definition.Threshold,
        definition.Min,
        definition.Max,
        definition.DurationSeconds,
        definition.Tolerance);

    /// <summary>
    /// Uses the declared id, or derives a stable one from the rule's content so that a rule without an id
    /// still keys its evaluations and alerts identically on every run.
    /// </summary>
    private static RuleId ResolveId(RuleDefinition definition)
    {
        if (!string.IsNullOrWhiteSpace(definition.Id))
        {
            return new RuleId(definition.Id.Trim());
        }

        var canonical = string.Join(
            '|',
            definition.Name?.Trim(),
            definition.Metric?.Trim(),
            definition.DeviceId?.Trim(),
            definition.Operator?.Trim(),
            Format(definition.Threshold),
            Format(definition.Min),
            Format(definition.Max),
            Format(definition.DurationSeconds),
            Format(definition.Tolerance));

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return new RuleId("auto-" + Convert.ToHexString(hash, 0, 6).ToLowerInvariant());

        static string Format(double? value) => value?.ToString("R", CultureInfo.InvariantCulture) ?? string.Empty;
    }

    [LoggerMessage(EventId = 2001, Level = LogLevel.Error, Message = "Rule #{Position} ({RuleId}) rejected: {Errors}")]
    private partial void LogRuleRejected(int position, string ruleId, string errors);

    [LoggerMessage(EventId = 2002, Level = LogLevel.Information, Message = "Rule #{Position} has no id; using derived id {RuleId}")]
    private partial void LogIdDerived(int position, string ruleId);

    [LoggerMessage(
        EventId = 2000,
        Level = LogLevel.Information,
        Message = "Loaded {Count} rules: {Enabled} enabled, {Disabled} disabled, {Rejected} rejected")]
    private partial void LogRulesLoaded(int count, int enabled, int disabled, int rejected);
}