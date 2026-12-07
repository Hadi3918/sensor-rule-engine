using System.Reflection;
using static SensorRules.Api.Tests.Architecture.SourceTree;

namespace SensorRules.Api.Tests.Architecture;

/// <summary>
/// The dependency rule: Api → Application + Infrastructure; Infrastructure → Application → Domain. Inner layers
/// never reference outer layers or infrastructure frameworks, and the Api talks only to the Application.
/// </summary>
public sealed class LayerDependencyTests
{
    private static readonly string[] InfrastructureFrameworks =
    [
        "Microsoft.EntityFrameworkCore",
        "Microsoft.AspNetCore",
        "Microsoft.Data.Sqlite",
        "System.Text.Json",
    ];

    /// <summary>The composition root wires the layers together, so it alone may name Infrastructure.</summary>
    private static readonly string[] CompositionRoot = ["src/SensorRules.Api/Program.cs", "src/SensorRules.Api/Hosting/ServiceRegistration.cs"];

    [Fact]
    public void Domain_does_not_depend_on_any_other_layer_or_framework()
    {
        var references = ReferencedAssemblyNames(DomainLayer);

        references.Should().NotContain([ApplicationLayer, InfrastructureLayer, ApiLayer]);
        references.Should().NotContain(name => InfrastructureFrameworks.Any(name.StartsWith));
    }

    [Fact]
    public void Application_depends_only_inward()
    {
        var references = ReferencedAssemblyNames(ApplicationLayer);

        references.Should().NotContain([InfrastructureLayer, ApiLayer]);
        references.Should().NotContain(name => InfrastructureFrameworks.Any(name.StartsWith));
    }

    [Fact]
    public void Infrastructure_does_not_depend_on_the_host()
    {
        ReferencedAssemblyNames(InfrastructureLayer).Should().NotContain(ApiLayer);
    }

    [Fact]
    public void Api_code_outside_the_composition_root_uses_only_the_application_layer()
    {
        var offending = CSharpFiles("src/SensorRules.Api")
            .Where(path => !CompositionRoot.Contains(Relative(path)))
            .SelectMany(path => File.ReadLines(path)
                .Where(line => line.Contains(DomainLayer, StringComparison.Ordinal) || line.Contains(InfrastructureLayer, StringComparison.Ordinal))
                .Select(line => $"{Relative(path)}: {line.Trim()}"));

        offending.Should().BeEmpty("endpoints and the CLI only dispatch Application commands and queries");
    }

    [Fact]
    public void Api_defines_no_response_objects_of_its_own()
    {
        SourceTypes(ApiLayer)
            .Where(type => type.Name.EndsWith("Response", StringComparison.Ordinal) || type.Name.EndsWith("Dto", StringComparison.Ordinal))
            .Should().BeEmpty("response objects come from the Application layer");
    }

    [Fact]
    public void Endpoints_take_only_the_mediator_and_framework_types()
    {
        var endpoints = Load(ApiLayer).GetType("SensorRules.Api.Endpoints.ApiEndpoints", throwOnError: true)!;
        var parameterTypes = endpoints
            .GetMethods(BindingFlags.NonPublic | BindingFlags.Static)
            .SelectMany(method => method.GetParameters())
            .Select(parameter => parameter.ParameterType)
            .ToList();

        parameterTypes.Should().Contain(typeof(Mediator.ISender));
        parameterTypes.Select(type => type.Assembly.GetName().Name).Should().NotContain([DomainLayer, InfrastructureLayer]);
    }

    private static List<string> ReferencedAssemblyNames(string assemblyName) =>
        Load(assemblyName)
            .GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .ToList();
}