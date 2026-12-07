namespace SensorRules.Api.Cli;

internal enum HostMode
{
    /// <summary>Serve the HTTP API (no command given).</summary>
    Api,

    /// <summary>Process the input once, print the report and exit.</summary>
    Process,

    /// <summary>Print usage and exit.</summary>
    Help,
}

/// <summary>
/// <c>process [--input &lt;path&gt;] [--rules &lt;path&gt;] [--database &lt;path&gt;] [--cooldown &lt;seconds&gt;]</c>, or no
/// command to run the API. Options become configuration keys, so they override appsettings and environment variables.
/// </summary>
internal sealed record CommandLine(HostMode Mode, string[] HostArgs, string? Error = null)
{
    public const string Usage = """
        Usage:
          SensorRules.Api                      Run the HTTP API (GET /api/v1/aggregates, /alerts, /readings).
          SensorRules.Api process [options]    Process the input file once, print the report and exit.

        Options for 'process':
          --input <path>        Readings file (JSON Lines). Default: data/readings.jsonl
          --rules <path>        Rules file (JSON).          Default: data/rules.json
          --database <path>     SQLite database file.       Default: data/sensor-rules.db
          --cooldown <seconds>  Alert cooldown.             Default: 300

        Exit codes: 0 processed, 1 failed (unreadable input or rules), 2 invalid command line.
        """;

    /// <summary>Command-line option to configuration key.</summary>
    public static IReadOnlyDictionary<string, string> SwitchMappings { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["--input"] = "SensorRules:InputPath",
        ["--rules"] = "SensorRules:RulesPath",
        ["--database"] = "SensorRules:DatabasePath",
        ["--cooldown"] = "SensorRules:Alerting:CooldownSeconds",
    };

    public static CommandLine Parse(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        if (args.Length == 0 || args[0].StartsWith('-'))
        {
            return args.Any(a => a is "--help" or "-h" or "-?")
                ? new CommandLine(HostMode.Help, [])
                : new CommandLine(HostMode.Api, args); // e.g. --urls; handled by the host
        }

        if (!args[0].Equals("process", StringComparison.OrdinalIgnoreCase))
        {
            return Invalid($"Unknown command '{args[0]}'.");
        }

        var options = args[1..];
        for (var i = 0; i < options.Length; i++)
        {
            var name = options[i].Split('=', 2)[0];
            if (name is "--help" or "-h" or "-?")
            {
                return new CommandLine(HostMode.Help, []);
            }

            if (!SwitchMappings.ContainsKey(name))
            {
                return Invalid($"Unknown option '{options[i]}'.");
            }

            if (!options[i].Contains('=', StringComparison.Ordinal) && (++i >= options.Length || options[i].StartsWith("--", StringComparison.Ordinal)))
            {
                return Invalid($"Option '{name}' needs a value.");
            }
        }

        return new CommandLine(HostMode.Process, options);
    }

    private static CommandLine Invalid(string error) => new(HostMode.Help, [], error);
}
