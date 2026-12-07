using Microsoft.OpenApi.Models;
using SensorRules.Api.Cli;
using SensorRules.Api.Endpoints;
using SensorRules.Api.Hosting;
using SensorRules.Infrastructure;

var commandLine = CommandLine.Parse(args);
if (commandLine.Mode == HostMode.Help)
{
    if (commandLine.Error is not null)
    {
        await Console.Error.WriteLineAsync(commandLine.Error);
    }

    await (commandLine.Error is null ? Console.Out : Console.Error).WriteLineAsync(CommandLine.Usage);
    return commandLine.Error is null ? ProcessCommand.Succeeded : ProcessCommand.InvalidUsage;
}

// Configuration files are read from the build output, so `dotnet run --project src/SensorRules.Api` works from
// the repository root; data paths in configuration stay relative to the working directory.
var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = commandLine.HostArgs, ContentRootPath = AppContext.BaseDirectory });
builder.Configuration.AddCommandLine(commandLine.HostArgs, new Dictionary<string, string>(CommandLine.SwitchMappings));
builder.Logging.AddSimpleConsole(console =>
{
    console.SingleLine = true;
    console.TimestampFormat = "HH:mm:ss ";
});

builder.Services.AddSensorRules(builder.Configuration);
builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Sensor Rules API",
        Version = "v1",
        Description = "Sensor ingestion, stateful rule engine, alerting and bucketed aggregation API.",
    });
});

var app = builder.Build();
await app.Services.EnsureDatabaseCreatedAsync();

if (commandLine.Mode == HostMode.Process)
{
    var result = await ProcessCommand.RunAsync(app.Services);
    await app.DisposeAsync(); // flushes the console logger so the report is printed after the log lines

    if (result.Report is not null)
    {
        await Console.Out.WriteLineAsync(result.Report.Render());
    }

    if (result.Error is not null)
    {
        await Console.Error.WriteLineAsync("Processing failed: " + result.Error);
    }

    return ProcessCommand.ExitCode(result);
}

if (app.Configuration.GetValue<bool>($"{SensorRulesHostOptions.Section}:{nameof(SensorRulesHostOptions.RunOnStartup)}"))
{
    var startup = await ProcessCommand.RunAsync(app.Services);
    if (startup.Report is not null)
    {
        app.Logger.LogInformation("Processed on startup:{NewLine}{Report}", Environment.NewLine, startup.Report.Render());
    }
    else
    {
        app.Logger.LogError("Processing on startup failed: {Error}", startup.Error);
    }
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseSwagger();
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/swagger/v1/swagger.json", "Sensor Rules API v1");
});

app.MapGet("/health", () => Results.Ok(new { status = "ok" })).ExcludeFromDescription();
app.MapSensorRulesApi();

await app.RunAsync();
return ProcessCommand.Succeeded;

/// <summary>Entry point; partial so integration tests can host it via WebApplicationFactory.</summary>
public partial class Program;