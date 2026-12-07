using SensorRules.Application.Abstractions.Messaging;
using SensorRules.Domain.Entities;
using static SensorRules.Api.Tests.Architecture.SourceTree;

namespace SensorRules.Api.Tests.Architecture;

/// <summary>Where each kind of type lives, and the size limit for every class.</summary>
public sealed class CqrsConventionTests
{
    private const int MaxLinesPerFile = 300;
    private const string RepositoriesNamespace = "SensorRules.Domain.Repositories";
    private const string EntitiesNamespace = "SensorRules.Domain.Entities";

    [Fact]
    public void Repository_interfaces_live_in_the_domain_next_to_the_entities()
    {
        var repositories = RepositoryInterfaces().ToList();

        repositories.Should().NotBeEmpty();
        repositories.Should().OnlyContain(type => type.Namespace == RepositoriesNamespace);
        SourceTypes(ApplicationLayer).Concat(SourceTypes(InfrastructureLayer)).Concat(SourceTypes(ApiLayer))
            .Where(type => type.IsInterface && type.Name.EndsWith("Repository", StringComparison.Ordinal))
            .Should().BeEmpty("repository contracts are defined by the domain");
    }

    [Fact]
    public void Each_repository_has_exactly_one_implementation_and_it_is_in_infrastructure()
    {
        var classes = new[] { DomainLayer, ApplicationLayer, InfrastructureLayer, ApiLayer }
            .SelectMany(SourceTypes)
            .Where(type => type is { IsClass: true, IsAbstract: false })
            .ToList();

        foreach (var repository in RepositoryInterfaces())
        {
            var implementations = classes.Where(repository.IsAssignableFrom).ToList();

            implementations.Should().ContainSingle($"{repository.Name} needs one implementation");
            implementations[0].Assembly.GetName().Name.Should().Be(InfrastructureLayer, $"{implementations[0].Name} implements {repository.Name}");
        }
    }

    [Fact]
    public void Entities_are_exactly_the_domain_types_with_an_identity()
    {
        var withIdentity = SourceTypes(DomainLayer)
            .Where(type => !type.IsInterface && type.GetInterfaces().Any(IsEntityInterface))
            .ToList();
        var inEntitiesNamespace = SourceTypes(DomainLayer)
            .Where(type => type.Namespace == EntitiesNamespace && !type.IsInterface && !type.IsNested)
            .ToList();

        withIdentity.Should().NotBeEmpty().And.OnlyContain(type => type.Namespace == EntitiesNamespace);
        inEntitiesNamespace.Should().BeEquivalentTo(withIdentity);
    }

    [Fact]
    public void Every_command_and_query_has_exactly_one_handler_and_an_application_response()
    {
        var classes = SourceTypes(ApplicationLayer).Where(type => type is { IsClass: true, IsAbstract: false }).ToList();
        var messages = classes
            .SelectMany(type => type.GetInterfaces()
                .Where(i => i.IsGenericType && (i.GetGenericTypeDefinition() == typeof(ICommand<>) || i.GetGenericTypeDefinition() == typeof(IQuery<>)))
                .Select(i => (Message: type, Result: i.GetGenericArguments()[0], IsCommand: i.GetGenericTypeDefinition() == typeof(ICommand<>))))
            .ToList();

        messages.Should().HaveCountGreaterThanOrEqualTo(4);
        foreach (var (message, result, isCommand) in messages)
        {
            var handler = (isCommand ? typeof(ICommandHandler<,>) : typeof(IQueryHandler<,>)).MakeGenericType(message, result);

            classes.Where(handler.IsAssignableFrom).Should().ContainSingle($"{message.Name} needs one handler");
            ApplicationTypesIn(result).Should().NotBeEmpty($"{message.Name} must answer with an Application response object");
        }
    }

    [Fact]
    public void No_source_file_is_longer_than_the_class_size_limit()
    {
        var tooLong = CSharpFiles("src").Concat(CSharpFiles("tests"))
            .Select(path => (Path: Relative(path), Lines: File.ReadLines(path).Count()))
            .Where(file => file.Lines > MaxLinesPerFile)
            .Select(file => $"{file.Path}: {file.Lines} lines");

        tooLong.Should().BeEmpty($"every class must stay within {MaxLinesPerFile} lines");
    }

    private static IEnumerable<Type> RepositoryInterfaces() =>
        SourceTypes(DomainLayer).Where(type =>
            type.IsInterface && (type.Name.EndsWith("Repository", StringComparison.Ordinal) || type.Name == "IUnitOfWork"));

    private static bool IsEntityInterface(Type type) => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEntity<>);

    private static IEnumerable<Type> ApplicationTypesIn(Type type) =>
        new[] { type }
            .Concat(type.IsGenericType ? type.GetGenericArguments().SelectMany(ApplicationTypesIn) : [])
            .Where(t => t.Assembly.GetName().Name == ApplicationLayer);
}