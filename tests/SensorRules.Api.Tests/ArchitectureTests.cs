using System.Reflection;

namespace SensorRules.Api.Tests;

/// <summary>
/// Guards the Clean Architecture dependency rule: Api → Infrastructure → Application → Domain.
/// Inner layers must never reference outer layers or infrastructure frameworks.
/// </summary>
public sealed class ArchitectureTests
{
    private const string Domain = "SensorRules.Domain";
    private const string Application = "SensorRules.Application";
    private const string Infrastructure = "SensorRules.Infrastructure";
    private const string Api = "SensorRules.Api";

    private static readonly string[] InfrastructureFrameworks =
    [
        "Microsoft.EntityFrameworkCore",
        "Microsoft.AspNetCore",
        "Microsoft.Data.Sqlite",
        "System.Text.Json",
    ];

    [Fact]
    public void Domain_does_not_depend_on_any_other_layer_or_framework()
    {
        var references = ReferencedAssemblyNames(Domain);

        references.Should().NotContain([Application, Infrastructure, Api]);
        references.Should().NotContain(name => InfrastructureFrameworks.Any(name.StartsWith));
    }

    [Fact]
    public void Application_depends_only_inward()
    {
        var references = ReferencedAssemblyNames(Application);

        references.Should().NotContain([Infrastructure, Api]);
        references.Should().NotContain(name => InfrastructureFrameworks.Any(name.StartsWith));
    }

    [Fact]
    public void Infrastructure_does_not_depend_on_the_host()
    {
        ReferencedAssemblyNames(Infrastructure).Should().NotContain(Api);
    }

    private static List<string> ReferencedAssemblyNames(string assemblyName) =>
        Assembly.Load(assemblyName)
            .GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .ToList();
}
