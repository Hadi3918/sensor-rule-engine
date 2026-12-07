using System.Runtime.CompilerServices;
using SensorRules.Application.Abstractions.External;
using SensorRules.Domain.Entities;
using SensorRules.Domain.Ingestion;
using SensorRules.Domain.Repositories;
using SensorRules.Domain.ValueObjects;
using SensorRules.Infrastructure.ExternalServices.Files;

namespace SensorRules.Application.Tests.Ingestion;

/// <summary>A source built from JSON Lines text in memory; reuses the real line parser.</summary>
internal sealed class InMemoryReadingSource(params string[] lines) : IReadingSource
{
    public string Description => "in-memory";

    public async IAsyncEnumerable<SourceRecord> ReadAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        for (var i = 0; i < lines.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return JsonlLineParser.Parse(i + 1, lines[i]);
        }

        await Task.CompletedTask;
    }

    public static string Line(string deviceId, string metric, string ts, double value, long seq) =>
        FormattableString.Invariant($$"""{"deviceId": "{{deviceId}}", "metric": "{{metric}}", "ts": "{{ts}}", "value": {{value}}, "seq": {{seq}}}""");
}