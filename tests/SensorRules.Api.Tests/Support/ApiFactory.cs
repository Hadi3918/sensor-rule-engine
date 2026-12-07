using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using SensorRules.Api.Cli;
using SensorRules.Application.Commands.ProcessReadings;

namespace SensorRules.Api.Tests.Support;

/// <summary>
/// The real host (same composition as production) over a temporary SQLite file. Input and rules default to the
/// supplied files and can be pointed elsewhere per factory.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"sensor-rules-api-{Guid.NewGuid():N}.db");
    private readonly Dictionary<string, string?> _settings;

    public ApiFactory(string? inputPath = null, string? rulesPath = null)
    {
        _settings = new Dictionary<string, string?>
        {
            ["SensorRules:DatabasePath"] = _databasePath,
            ["SensorRules:InputPath"] = inputPath ?? TestData.ReadingsPath,
            ["SensorRules:RulesPath"] = rulesPath ?? TestData.RulesPath,
            ["SensorRules:RunOnStartup"] = "false",
            ["Logging:LogLevel:Default"] = "Error",
        };
    }

    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web);

    /// <summary>Runs the <c>process</c> command against this host's configuration and database.</summary>
    internal Task<ProcessReadingsResult> ProcessAsync() => ProcessCommand.RunAsync(Services);

    public async Task<T> GetAsync<T>(string url)
    {
        using var client = CreateClient();
        using var response = await client.GetAsync(new Uri(url, UriKind.Relative));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(_settings));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        SqliteConnection.ClearAllPools();
        File.Delete(_databasePath);
    }
}

/// <summary>One host over the supplied data, processed once and shared by the read-only endpoint tests.</summary>
public sealed class SuppliedDataApi : IAsyncLifetime
{
    public ApiFactory Factory { get; } = new();

    public async Task InitializeAsync()
    {
        var result = await Factory.ProcessAsync();
        if (!result.Succeeded)
        {
            throw new InvalidOperationException("Processing the supplied data failed: " + result.Error);
        }
    }

    public async Task DisposeAsync() => await Factory.DisposeAsync();
}

[CollectionDefinition(Name)]
public sealed class SuppliedDataCollection : ICollectionFixture<SuppliedDataApi>
{
    public const string Name = "Supplied data API";
}