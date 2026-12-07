using System.Diagnostics;
using Microsoft.Data.Sqlite;
using SensorRules.Api.Tests.Support;

namespace SensorRules.Api.Tests;

/// <summary>
/// Runs the built application as a separate process, exactly as a user would, to check the command-line
/// contract: exit codes, where output goes, and that the report follows the log lines.
/// </summary>
public sealed class CliProcessTests : IDisposable
{
    private readonly string _database = Path.Combine(Path.GetTempPath(), $"sensor-rules-cli-{Guid.NewGuid():N}.db");

    [Fact]
    public async Task Process_prints_the_report_after_the_logs_and_exits_0_and_a_rerun_is_idempotent()
    {
        var first = await RunAsync("process", "--database", _database);

        first.ExitCode.Should().Be(0, first.StdErr);
        first.StdOut.Should().MatchRegex(@"(?m)^  Total lines read \.+ 2150\r?$");
        first.StdOut.Should().MatchRegex(@"(?m)^  Invalid records rejected \.+ 12\r?$", "appsettings.json (physical limits) must be loaded");
        first.StdOut.Should().MatchRegex(@"(?m)^  Alerts generated \.+ 4\r?$");
        first.StdOut.IndexOf("Processing report", StringComparison.Ordinal)
            .Should().BeGreaterThan(first.StdOut.LastIndexOf(" info: ", StringComparison.Ordinal), "the report is printed after the log lines");

        var second = await RunAsync("process", "--database", _database);

        second.ExitCode.Should().Be(0, second.StdErr);
        second.StdOut.Should().MatchRegex(@"(?m)^  Stored readings \.+ 0 new\r?$").And.Contain("idempotent re-run");
    }

    [Fact]
    public async Task Cooldown_option_overrides_configuration()
    {
        var result = await RunAsync("process", "--database", _database, "--cooldown=60");

        result.ExitCode.Should().Be(0, result.StdErr);
        result.StdOut.Should().MatchRegex(@"(?m)^  Alerts generated \.+ 5\r?$", "COMP-01's episodes 70 s apart are no longer merged");
    }

    [Fact]
    public async Task Missing_input_exits_1_with_the_reason_on_stderr()
    {
        var result = await RunAsync("process", "--database", _database, "--input", "does-not-exist.jsonl");

        result.ExitCode.Should().Be(1);
        result.StdErr.Should().Contain("Input file not found").And.Contain("does-not-exist.jsonl");
        result.StdOut.Should().NotContain("Processing report");
    }

    [Fact]
    public async Task Invalid_command_line_exits_2_with_usage_on_stderr()
    {
        var result = await RunAsync("process", "--bogus", "x");

        result.ExitCode.Should().Be(2);
        result.StdErr.Should().Contain("Unknown option '--bogus'").And.Contain("Usage:");
    }

    [Fact]
    public async Task Help_exits_0_with_usage_on_stdout()
    {
        var result = await RunAsync("--help");

        result.ExitCode.Should().Be(0);
        result.StdOut.Should().Contain("Usage:").And.Contain("--cooldown");
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        File.Delete(_database);
    }

    private static async Task<(int ExitCode, string StdOut, string StdErr)> RunAsync(params string[] args)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            // The working directory is the repository root, so the default data/ paths resolve as documented.
            WorkingDirectory = Path.GetDirectoryName(Path.GetDirectoryName(TestData.ReadingsPath))!,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.ArgumentList.Add(ApplicationPath());
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        start.Environment["DOTNET_ENVIRONMENT"] = "Production";
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";

        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await process.WaitForExitAsync(timeout.Token);
        return (process.ExitCode, await stdout, await stderr);
    }

    /// <summary>The application as built next to these tests (same configuration).</summary>
    private static string ApplicationPath()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "SensorRules.Api.dll");
        File.Exists(Path.ChangeExtension(path, ".runtimeconfig.json")).Should().BeTrue("the referenced application must be runnable from the test output");
        return path;
    }
}
