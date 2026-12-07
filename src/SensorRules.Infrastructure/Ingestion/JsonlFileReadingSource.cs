using System.Runtime.CompilerServices;
using System.Text;
using SensorRules.Application.Ports;
using SensorRules.Domain.Ingestion;

namespace SensorRules.Infrastructure.Ingestion;

/// <summary>Streams a JSON Lines file one line at a time; memory use does not grow with file size.</summary>
public sealed class JsonlFileReadingSource(string path) : IReadingSource
{
    public string Description => path;

    public async IAsyncEnumerable<SourceRecord> ReadAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using var reader = new StreamReader(path, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var lineNumber = 0;

        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            lineNumber++;
            yield return JsonlLineParser.Parse(lineNumber, line);
        }
    }
}
