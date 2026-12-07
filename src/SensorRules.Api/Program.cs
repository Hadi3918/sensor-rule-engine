var builder = WebApplication.CreateBuilder(args);

var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

await app.RunAsync();

/// <summary>Entry point; partial so integration tests can host it via WebApplicationFactory.</summary>
public partial class Program;
