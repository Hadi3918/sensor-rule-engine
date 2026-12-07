using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using SensorRules.Domain.Entities;
using SensorRules.Domain.Rules;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Application.Services.Processing;

/// <summary>
/// A stable hash of every setting that shapes derived data: each rule (id, name used in reasons, enabled
/// flag, scope, operator, parameters) and the alert cooldown. When it differs from the previous run's,
/// all stored series are re-evaluated, so stored results never mix old and new rules.
/// </summary>
public static class EvaluationFingerprint
{
    public static string Compute(RuleSet ruleSet, TimeSpan alertCooldown)
    {
        ArgumentNullException.ThrowIfNull(ruleSet);

        var lines = ruleSet.All
            .Select(b => b.Rule)
            .OrderBy(r => r.Id.Value, StringComparer.Ordinal)
            .Select(r => string.Join(
                '|',
                r.Id.Value,
                r.Name,
                r.Enabled ? "1" : "0",
                r.Metric,
                r.DeviceId ?? string.Empty,
                r.OperatorName,
                Format(r.Parameters.Threshold),
                Format(r.Parameters.Min),
                Format(r.Parameters.Max),
                Format(r.Parameters.DurationSeconds),
                Format(r.Parameters.Tolerance)))
            .Append("cooldown|" + alertCooldown.Ticks.ToString(CultureInfo.InvariantCulture));

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines)));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string Format(double? value) => value?.ToString("R", CultureInfo.InvariantCulture) ?? string.Empty;
}