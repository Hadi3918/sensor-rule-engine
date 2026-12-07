using System.Text.Json;
using System.Text.Json.Serialization;
using SensorRules.Application.Abstractions.External;
using SensorRules.Application.Services.Rules;
using SensorRules.Domain.Entities;
using SensorRules.Domain.Repositories;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Infrastructure.ExternalServices.Files;

/// <summary>
/// Reads rule definitions from a JSON file. The root may be an array of rules or an object with a
/// <c>rules</c> array. Each entry is read on its own, so one malformed entry rejects only that rule.
/// </summary>
public sealed class JsonFileRuleSource(string path) : IRuleSource
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    public string Description => GetDescription();

    private string GetDescription()
    {
        return path;
    }

    public async Task<IReadOnlyList<RuleDefinition>> LoadAsync(CancellationToken cancellationToken = default)
    {
        JsonDocument document;
        try
        {
            var stream = File.OpenRead(path);
            await using (stream.ConfigureAwait(false))
            {
                document = await JsonDocument.ParseAsync(stream, DocumentOptions, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new RuleSourceException($"Rules file '{path}' cannot be read: {ex.Message}", ex);
        }
        catch (JsonException ex)
        {
            throw new RuleSourceException($"Rules file '{path}' is not valid JSON: {ex.Message}", ex);
        }

        using (document)
        {
            return RuleEntries(document.RootElement).Select(ReadEntry).ToList();
        }
    }

    private JsonElement.ArrayEnumerator RuleEntries(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Array)
        {
            return root.EnumerateArray();
        }

        if (root.ValueKind == JsonValueKind.Object
            && root.TryGetProperty("rules", out var rules)
            && rules.ValueKind == JsonValueKind.Array)
        {
            return rules.EnumerateArray();
        }

        throw new RuleSourceException($"Rules file '{path}' must contain an array of rules or an object with a 'rules' array.");
    }

    private static RuleDefinition ReadEntry(JsonElement entry)
    {
        if (entry.ValueKind != JsonValueKind.Object)
        {
            return new RuleDefinition { FormatError = $"rule entry must be a JSON object but was {entry.ValueKind}" };
        }

        try
        {
            return entry.Deserialize<RuleDefinition>(SerializerOptions) ?? new RuleDefinition { FormatError = "rule entry is empty" };
        }
        catch (JsonException ex)
        {
            var id = entry.TryGetProperty("id", out var idElement) && idElement.ValueKind == JsonValueKind.String
                ? idElement.GetString()
                : null;
            return new RuleDefinition { Id = id, FormatError = $"rule entry cannot be read: {ex.Message}" };
        }
    }
}