using SensorRules.Domain.Entities;
using SensorRules.Domain.Ingestion;
using SensorRules.Domain.ValueObjects;
using SensorRules.Infrastructure.ExternalServices.Files;

namespace SensorRules.Application.Tests.Ingestion;

public sealed class JsonlFileReadingSourceTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"readings-{Guid.NewGuid():N}.jsonl");

    [Fact]
    public async Task Streams_every_line_with_its_1_based_line_number()
    {
        await File.WriteAllTextAsync(_path, string.Join('\n',
            """{"deviceId": "A", "metric": "m", "ts": "2025-06-01T08:00:00Z", "value": 1, "seq": 1}""",
            "",
            "{broken"));

        var records = new List<SourceRecord>();
        await foreach (var record in new JsonlFileReadingSource(_path).ReadAsync())
        {
            records.Add(record);
        }

        records.Should().HaveCount(3);
        records.Select(r => r.LineNumber).Should().Equal(1, 2, 3);
        records[0].Should().BeOfType<CandidateRecord>();
        records[1].Should().BeOfType<BlankRecord>();
        records[2].Should().BeOfType<MalformedRecord>();
    }

    [Fact]
    public void Description_is_the_file_path()
    {
        new JsonlFileReadingSource(_path).Description.Should().Be(_path);
    }

    public void Dispose() => File.Delete(_path);
}