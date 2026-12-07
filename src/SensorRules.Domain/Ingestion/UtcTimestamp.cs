using System.Globalization;
using SensorRules.Domain.Entities;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Ingestion;

/// <summary>
/// Parses the ISO-8601 UTC timestamps the input contract requires.
/// A timestamp must state UTC explicitly (<c>Z</c> or <c>+00:00</c>): a timestamp without an offset
/// is ambiguous, and guessing its zone would silently shift readings in event time.
/// </summary>
public static class UtcTimestamp
{
    private const string Format = "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK";

    /// <returns><c>null</c> on success; otherwise the reason the text was rejected.</returns>
    public static RejectionReason? TryParse(string text, out DateTimeOffset value)
    {
        ArgumentNullException.ThrowIfNull(text);
        value = default;

        if (!HasExplicitOffset(text))
        {
            return RejectionReason.NonUtcTimestamp;
        }

        if (!DateTimeOffset.TryParseExact(text, Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return RejectionReason.InvalidTimestamp;
        }

        if (parsed.Offset != TimeSpan.Zero)
        {
            return RejectionReason.NonUtcTimestamp;
        }

        value = parsed;
        return null;
    }

    private static bool HasExplicitOffset(string text) =>
        text.EndsWith('Z')
        || (text.Length >= 6 && (text[^6] is '+' or '-') && text[^3] == ':');
}