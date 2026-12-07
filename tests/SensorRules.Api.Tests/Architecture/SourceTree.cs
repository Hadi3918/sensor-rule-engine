using System.Reflection;
using System.Runtime.CompilerServices;

namespace SensorRules.Api.Tests.Architecture;

/// <summary>The production assemblies and the repository's source files, for the architecture tests.</summary>
internal static class SourceTree
{
    public const string DomainLayer = "SensorRules.Domain";
    public const string ApplicationLayer = "SensorRules.Application";
    public const string InfrastructureLayer = "SensorRules.Infrastructure";
    public const string ApiLayer = "SensorRules.Api";

    public static string RepositoryRoot { get; } = FindRepositoryRoot();

    public static Assembly Load(string assemblyName) => Assembly.Load(assemblyName);

    /// <summary>Types written in source: compiler-generated closures, state machines and the like are left out.</summary>
    public static IEnumerable<Type> SourceTypes(string assemblyName) =>
        Load(assemblyName).GetTypes().Where(type =>
            !type.Name.Contains('<', StringComparison.Ordinal) &&
            type.GetCustomAttribute<CompilerGeneratedAttribute>() is null &&
            type.Namespace?.StartsWith("SensorRules", StringComparison.Ordinal) == true);

    /// <summary>Every C# file under <paramref name="relativeFolder"/>, without build output.</summary>
    public static IEnumerable<string> CSharpFiles(string relativeFolder) =>
        Directory.EnumerateFiles(Path.Combine(RepositoryRoot, relativeFolder), "*.cs", SearchOption.AllDirectories)
            .Where(path => !IsBuildOutput(path));

    public static string Relative(string path) => Path.GetRelativePath(RepositoryRoot, path).Replace('\\', '/');

    private static bool IsBuildOutput(string path)
    {
        var segments = Relative(path).Split('/');
        return segments.Contains("obj") || segments.Contains("bin");
    }

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "SensorRules.sln")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("SensorRules.sln not found above " + AppContext.BaseDirectory);
    }
}