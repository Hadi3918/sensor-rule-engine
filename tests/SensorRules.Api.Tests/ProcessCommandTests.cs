using SensorRules.Api.Cli;
using SensorRules.Api.Tests.Support;

namespace SensorRules.Api.Tests;

public sealed class ProcessCommandTests
{
    [Fact]
    public async Task Process_reports_the_run_and_a_rerun_is_idempotent()
    {
        await using var factory = new ApiFactory();

        var first = await factory.ProcessAsync();
        var second = await factory.ProcessAsync();

        first.ExitCode.Should().Be(ProcessCommand.Succeeded);
        first.Report!["Stored readings"].Should().Be("2100 new");
        first.Report["Alerts generated"].Should().Be("4");

        second.ExitCode.Should().Be(ProcessCommand.Succeeded);
        second.Report!["Stored readings"].Should().Be("0 new");
        second.Report.Render().Should().Contain("idempotent re-run");
    }

    [Fact]
    public async Task Missing_input_fails_with_exit_code_1()
    {
        await using var factory = new ApiFactory(inputPath: Path.Combine(Path.GetTempPath(), "missing-readings.jsonl"));

        var result = await factory.ProcessAsync();

        result.ExitCode.Should().Be(ProcessCommand.Failed);
        result.Report.Should().BeNull();
        result.Error.Should().Contain("Input file not found");
    }

    [Fact]
    public async Task Unreadable_rules_fail_with_exit_code_1()
    {
        await using var factory = new ApiFactory(rulesPath: Path.Combine(Path.GetTempPath(), "missing-rules.json"));

        var result = await factory.ProcessAsync();

        result.ExitCode.Should().Be(ProcessCommand.Failed);
        result.Error.Should().Contain("missing-rules.json");
    }
}

public sealed class CommandLineTests
{
    [Fact]
    public void No_arguments_runs_the_api() =>
        CommandLine.Parse([]).Should().BeEquivalentTo(new CommandLine(HostMode.Api, []));

    [Fact]
    public void Host_options_without_a_command_are_passed_to_the_api() =>
        CommandLine.Parse(["--urls", "http://localhost:5000"]).Mode.Should().Be(HostMode.Api);

    [Theory]
    [InlineData("process")]
    [InlineData("PROCESS", "--input", "a.jsonl")]
    [InlineData("process", "--input", "a.jsonl", "--rules", "r.json", "--database", "x.db", "--cooldown", "60")]
    [InlineData("process", "--input=a.jsonl", "--cooldown=0")]
    public void Process_accepts_its_options(params string[] args)
    {
        var parsed = CommandLine.Parse(args);

        parsed.Mode.Should().Be(HostMode.Process);
        parsed.Error.Should().BeNull();
        parsed.HostArgs.Should().Equal(args[1..]);
    }

    [Theory]
    [InlineData("Unknown command", "serve")]
    [InlineData("Unknown option", "process", "--bogus", "x")]
    [InlineData("needs a value", "process", "--input")]
    [InlineData("needs a value", "process", "--input", "--rules", "r.json")]
    public void Invalid_command_lines_are_rejected(string error, params string[] args)
    {
        var parsed = CommandLine.Parse(args);

        parsed.Mode.Should().Be(HostMode.Help);
        parsed.Error.Should().Contain(error);
    }

    [Fact]
    public void Options_map_to_configuration_keys() =>
        CommandLine.SwitchMappings["--cooldown"].Should().Be("SensorRules:Alerting:CooldownSeconds");
}
