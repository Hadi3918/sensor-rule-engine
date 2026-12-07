using SensorRules.Application.Commands.ProcessReadings;
using SensorRules.Application.Services.Processing;
using SensorRules.Application.Tests.Ingestion;
using SensorRules.Infrastructure.ExternalServices.Files;

namespace SensorRules.Application.Tests.Processing;

public sealed class ProcessingReportTests : IAsyncLifetime
{
    private TestDatabase _database = null!;

    public async Task InitializeAsync() => _database = await TestDatabase.CreateAsync();

    public async Task DisposeAsync() => await _database.DisposeAsync();

    [Fact]
    public async Task Report_contains_every_required_count_for_the_supplied_file()
    {
        var report = ProcessingReport.From(await ProcessSuppliedFileAsync(), "data/readings.jsonl");

        report["Total lines read"].Should().Be("2150");
        report["Parsed readings"].Should().Be("2149");
        report["Stored readings"].Should().Be("2100 new");
        report["Duplicates removed"].Should().Be("38");
        report["Invalid records rejected"].Should().Be("12");
        report["Rules loaded"].Should().Be("11 (10 enabled, 1 disabled)");
        report["Rule evaluations performed"].Should().Be("4619");
        report["Acceptable readings"].Should().Be("1904");
        report["Unacceptable readings"].Should().Be("196");
        report["Rule violations"].Should().Be("202");
        report["Alerts generated"].Should().Be("4");
        report.Note.Should().BeNull();
        report.Sections.SelectMany(s => s.Lines).Should().NotContain(l => l.Label == "Blank lines skipped", "the supplied file has none");
    }

    [Fact]
    public async Task Counts_add_up()
    {
        var outcome = await ProcessSuppliedFileAsync();
        var ingestion = outcome.Ingestion;

        (ingestion.BlankLines + ingestion.MalformedRecords + ingestion.ParsedRecords).Should().Be(ingestion.TotalLines);
        (ingestion.InvalidRecords + ingestion.DuplicatesRemoved + outcome.NewReadingsStored + outcome.AlreadyStored)
            .Should().Be(ingestion.ParsedRecords);
        (outcome.AcceptableEvaluated + outcome.UnacceptableEvaluated).Should().Be(outcome.ReadingsEvaluated);
        outcome.RuleViolations.Should().BeGreaterThanOrEqualTo(outcome.UnacceptableEvaluated, "every unacceptable reading has at least one violation");
        outcome.Alerts.Raised.Sum(a => a.EpisodeCount).Should().Be(outcome.QualifyingEpisodes);
    }

    [Fact]
    public async Task Rerun_report_explains_that_nothing_changed()
    {
        await ProcessSuppliedFileAsync();

        var report = ProcessingReport.From(await ProcessSuppliedFileAsync(), "data/readings.jsonl");

        report["Stored readings"].Should().Be("0 new");
        report["Rule evaluations performed"].Should().Be("0");
        report["Alerts generated"].Should().Be("0");
        report["Readings"].Should().Be("2100 (1904 acceptable, 196 unacceptable)");
        report["Alerts"].Should().Be("4");
        report.Note.Should().Contain("idempotent re-run");
    }

    [Fact]
    public async Task Rendered_report_is_aligned_and_complete()
    {
        var rendered = ProcessingReport.From(await ProcessSuppliedFileAsync(), "data/readings.jsonl").Render();

        rendered.Should().Contain("Source: data/readings.jsonl");
        rendered.Should().MatchRegex(@"(?m)^  Total lines read \.+ 2150\r?$");
        rendered.Should().MatchRegex(@"(?m)^    MalformedRecord \.+ 1\r?$");
        rendered.Should().MatchRegex(@"(?m)^    OutOfPhysicalRange \.+ 3\r?$");
        rendered.Should().MatchRegex(@"(?m)^    episodes merged by cooldown \.+ 3\r?$");

        var valueColumns = rendered.Split('\n')
            .Where(l => l.Contains(" .", StringComparison.Ordinal))
            .Select(l => l.LastIndexOf(". ", StringComparison.Ordinal))
            .Distinct();
        valueColumns.Should().ContainSingle("values start in one column");
    }

    [Fact]
    public async Task Blank_lines_are_counted_and_reported()
    {
        var outcome = await _database.ProcessAsync(
            new InMemoryReadingSource(
                InMemoryReadingSource.Line("PUMP-09", "temperature", "2025-06-01T08:00:00Z", 70, 1),
                string.Empty,
                "   ",
                InMemoryReadingSource.Line("PUMP-09", "temperature", "2025-06-01T08:00:10Z", 71, 2)),
            new InMemoryRuleSource());
        var report = ProcessingReport.From(outcome, "in-memory");

        report["Total lines read"].Should().Be("4");
        report["Blank lines skipped"].Should().Be("2");
        report["Parsed readings"].Should().Be("2");
        report["Acceptable readings"].Should().Be("2", "no rules: nothing can be violated");
    }

    private Task<ProcessingOutcome> ProcessSuppliedFileAsync() =>
        _database.ProcessAsync(new JsonlFileReadingSource(TestData.ReadingsPath), new JsonFileRuleSource(TestData.RulesPath));
}