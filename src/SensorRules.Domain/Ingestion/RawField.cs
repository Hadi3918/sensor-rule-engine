using SensorRules.Domain.Entities;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Ingestion;

public enum RawFieldKind
{
    Missing,
    Null,
    String,
    Number,
    Other,
}

/// <summary>
/// A field exactly as an input source saw it, before any interpretation.
/// Keeping the raw shape lets the domain — not the parser — decide what is valid,
/// so every input format (JSONL today, CSV or a broker tomorrow) shares the same validation rules.
/// </summary>
/// <param name="Kind">The syntactic kind of the field.</param>
/// <param name="Text">String content, the number literal as written, or a description for <see cref="RawFieldKind.Other"/>.</param>
public readonly record struct RawField(RawFieldKind Kind, string? Text)
{
    public static RawField Missing => GetMissing();

    private static RawField GetMissing()
    {
        return new(RawFieldKind.Missing, null);
    }

    public static RawField Null => GetNull();

    private static RawField GetNull()
    {
        return new(RawFieldKind.Null, null);
    }

    public static RawField OfString(string value) => new(RawFieldKind.String, value);

    /// <param name="literal">The number literal exactly as written in the source, e.g. <c>67.21</c> or <c>1e3</c>.</param>
    public static RawField OfNumber(string literal) => new(RawFieldKind.Number, literal);

    /// <param name="description">What the field actually was, e.g. <c>boolean</c> or <c>array</c>.</param>
    public static RawField OfOther(string description) => new(RawFieldKind.Other, description);

    public bool IsAbsent => DetermineIsAbsent();

    private bool DetermineIsAbsent()
    {
        return Kind is RawFieldKind.Missing or RawFieldKind.Null;
    }

    public override string ToString() => Kind switch
    {
        RawFieldKind.Missing => "<missing>",
        RawFieldKind.Null => "null",
        RawFieldKind.String => $"\"{Text}\"",
        RawFieldKind.Number => Text ?? string.Empty,
        _ => $"<{Text}>",
    };
}