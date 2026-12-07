using System.Globalization;
using SensorRules.Domain.Entities;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Rules.Operators;

/// <summary>Shared parameter validation and access for operators.</summary>
internal static class ParameterChecks
{
    public static void RequireFinite(List<string> errors, double? value, string name)
    {
        if (value is null)
        {
            errors.Add($"'{name}' is required");
        }
        else if (!double.IsFinite(value.Value))
        {
            errors.Add($"'{name}' must be a finite number");
        }
    }

    /// <summary>Reads a parameter that validation guaranteed; a missing value here is a programming error.</summary>
    public static double Required(double? value, string name, string operatorName) =>
        value ?? throw new InvalidOperationException(
            $"Operator {operatorName} was evaluated without '{name}'; rule definitions must be validated before evaluation.");

    public static string Format(double value) => value.ToString("R", CultureInfo.InvariantCulture);
}