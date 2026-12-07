using SensorRules.Application.Abstractions.External;
using SensorRules.Domain.Entities;
using SensorRules.Domain.Repositories;
using SensorRules.Domain.ValueObjects;
using SensorRules.Infrastructure.ExternalServices.Files;

namespace SensorRules.Application.Tests.Rules;

public sealed class JsonFileRuleSourceTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"rules-{Guid.NewGuid():N}.json");

    [Fact]
    public async Task Reads_an_array_of_rules()
    {
        await File.WriteAllTextAsync(_path, """
            [
              { "id": "R-1", "name": "Hot", "enabled": true, "metric": "temperature", "deviceId": "PUMP-01",
                "operator": "SustainedAbove", "threshold": 80, "durationSeconds": 30 },
              { "id": "R-2", "name": "Band", "metric": "pressure", "operator": "Between", "min": 1.5, "max": 2 },
            ]
            """);

        var definitions = await new JsonFileRuleSource(_path).LoadAsync();

        definitions.Should().HaveCount(2);
        definitions[0].Should().BeEquivalentTo(new
        {
            Id = "R-1",
            Name = "Hot",
            Enabled = true,
            Metric = "temperature",
            DeviceId = "PUMP-01",
            Operator = "SustainedAbove",
            Threshold = 80.0,
            DurationSeconds = 30.0,
        });
        definitions[1].Enabled.Should().BeNull();
        (definitions[1].Min, definitions[1].Max).Should().Be((1.5, 2.0));
    }

    [Fact]
    public async Task Reads_an_object_with_a_rules_array_and_case_insensitive_names()
    {
        await File.WriteAllTextAsync(_path, """{ "rules": [ { "Id": "R-1", "Operator": "Equal", "Threshold": "0" } ] }""");

        var definition = (await new JsonFileRuleSource(_path).LoadAsync()).Single();

        definition.Id.Should().Be("R-1");
        definition.Operator.Should().Be("Equal");
        definition.Threshold.Should().Be(0, "numbers written as strings are accepted");
    }

    [Fact]
    public async Task An_unreadable_entry_is_reported_without_failing_the_others()
    {
        await File.WriteAllTextAsync(_path, """
            [ { "id": "R-1", "threshold": { "nested": true } }, "not a rule", { "id": "R-3", "operator": "LessThan" } ]
            """);

        var definitions = await new JsonFileRuleSource(_path).LoadAsync();

        definitions[0].Id.Should().Be("R-1");
        definitions[0].FormatError.Should().Contain("cannot be read");
        definitions[1].FormatError.Should().Contain("JSON object");
        definitions[2].FormatError.Should().BeNull();
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("""{ "something": [] }""")]
    [InlineData("42")]
    public async Task Unusable_file_fails_fast(string content)
    {
        await File.WriteAllTextAsync(_path, content);

        var act = () => new JsonFileRuleSource(_path).LoadAsync();

        await act.Should().ThrowAsync<RuleSourceException>();
    }

    [Fact]
    public async Task Missing_file_fails_fast()
    {
        var act = () => new JsonFileRuleSource(_path + ".missing").LoadAsync();

        await act.Should().ThrowAsync<RuleSourceException>().WithMessage("*cannot be read*");
    }

    [Fact]
    public async Task Supplied_seed_file_is_readable()
    {
        var definitions = await new JsonFileRuleSource(TestData.RulesPath).LoadAsync();

        definitions.Should().HaveCount(11);
        definitions.Should().OnlyContain(d => d.FormatError == null);
    }

    public void Dispose() => File.Delete(_path);
}