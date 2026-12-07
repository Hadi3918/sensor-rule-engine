using System.Runtime.CompilerServices;
using System.Text;
using SensorRules.Application.Abstractions.External;
using SensorRules.Domain.Ingestion;

namespace SensorRules.Infrastructure.ExternalServices.Files;

/// <summary>Streams a JSON Lines file one line at a time; memory use does not grow with file size.</summary>
public sealed class JsonlFileReadingSource(string path) : IReadingSource
{
    public string Description => GetDescription();

    private string GetDescription()
    {
        return path;
    }

    /// <exception cref="ReadingSourceException">The file does not exist or cannot be opened.</exception>
    public async IAsyncEnumerable<SourceRecord> ReadAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using var reader = Open();
        var lineNumber = 0;

        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            lineNumber++;
            yield return JsonlLineParser.Parse(lineNumber, line);
        }
    }

    private StreamReader Open()
    {
        try
        {
            return new StreamReader(path, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            throw new ReadingSourceException($"Input file not found: {Path.GetFullPath(path)}", ex);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ReadingSourceException($"Input file '{Path.GetFullPath(path)}' cannot be opened: {ex.Message}", ex);
        }
    }
}