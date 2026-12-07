namespace SensorRules.Application.Tests;

/// <summary>Locates the repository's seed data so tests run against the real supplied input.</summary>
internal static class TestData
{
    private static readonly Lazy<string> RepositoryRoot = new(FindRepositoryRoot);

    public static string ReadingsPath => Path.Combine(RepositoryRoot.Value, "data", "readings.jsonl");

    public static string RulesPath => Path.Combine(RepositoryRoot.Value, "data", "rules.json");

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "SensorRules.sln")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("Repository root (SensorRules.sln) not found above " + AppContext.BaseDirectory);
    }
}
