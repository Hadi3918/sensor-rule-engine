using System.Text.Json;
using SensorRules.Domain.Entities;
using SensorRules.Domain.Ingestion;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Infrastructure.ExternalServices.Files;

/// <summary>
/// Maps one JSON Lines line to a <see cref="SourceRecord"/>. It only decides whether the line is a
/// JSON object and captures each field's raw shape; whether the values are acceptable is the domain's call.
/// </summary>
public static class JsonlLineParser
{
    public static SourceRecord Parse(int lineNumber, string line)
    {
        ArgumentNullException.ThrowIfNull(line);

        if (string.IsNullOrWhiteSpace(line))
        {
            return new BlankRecord(lineNumber);
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(line);
        }
        catch (JsonException ex)
        {
            return new MalformedRecord(lineNumber, $"invalid JSON: {ex.Message}");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return new MalformedRecord(lineNumber, $"expected a JSON object but found {Describe(root.ValueKind)}");
            }

            return new CandidateRecord(new ReadingCandidate(
                lineNumber,
                Field(root, "deviceId"),
                Field(root, "metric"),
                Field(root, "ts"),
                Field(root, "value"),
                Field(root, "seq")));
        }
    }

    private static RawField Field(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var element))
        {
            return RawField.Missing;
        }

        return element.ValueKind switch
        {
            JsonValueKind.Null => RawField.Null,
            JsonValueKind.String => RawField.OfString(element.GetString()!),
            JsonValueKind.Number => RawField.OfNumber(element.GetRawText()),
            var kind => RawField.OfOther(Describe(kind)),
        };
    }

    private static string Describe(JsonValueKind kind) => kind switch
    {
        JsonValueKind.True or JsonValueKind.False => "boolean",
        JsonValueKind.Object => "object",
        JsonValueKind.Array => "array",
        JsonValueKind.String => "string",
        JsonValueKind.Number => "number",
        JsonValueKind.Null => "null",
        _ => "undefined",
    };
}