using System.Reflection;
using NetArchTest.Rules;

namespace ShweEain.ArchitectureTests;

/// <summary>
/// Enforces the boundaries in BOUNDED_CONTEXTS.md §4 and ADR-0002 as the solution grows.
/// Phase 03 covers the hosts and building blocks; Phase 05 adds the first module (Location): the domain has no
/// framework or persistence dependencies and the application layer does not know the infrastructure.
/// </summary>
public sealed class DependencyRulesTests
{
    private static readonly Assembly Hosting = typeof(ShweEain.BuildingBlocks.Hosting.HealthCheckTags).Assembly;
    private static readonly Assembly Infrastructure = typeof(ShweEain.BuildingBlocks.Infrastructure.PostgresOptions).Assembly;
    private static readonly Assembly Gateway = Assembly.Load("ShweEain.Gateway");
    private static readonly Assembly CoreApi = Assembly.Load("ShweEain.Core.Api");
    private static readonly Assembly SearchApi = Assembly.Load("ShweEain.Search.Api");

    private static readonly Assembly LocationDomain = typeof(ShweEain.Location.Domain.TransitStation).Assembly;
    private static readonly Assembly LocationApplication = typeof(ShweEain.Location.Application.LocationService).Assembly;
    private static readonly Assembly LocationInfrastructure = typeof(ShweEain.Location.Infrastructure.LocationModule).Assembly;

    private static readonly string[] HostNamespaces = ["ShweEain.Gateway", "ShweEain.Core", "ShweEain.Search"];
    private static readonly string[] DataClients = ["Npgsql", "RabbitMQ.Client", "StackExchange.Redis"];
    private static readonly string[] Frameworks = ["Microsoft.EntityFrameworkCore", "NetTopologySuite", "Microsoft.AspNetCore", "Microsoft.Extensions"];

    [Fact]
    public void Location_domain_depends_on_nothing_but_the_base_library()
    {
        // Clean Architecture: the domain knows no persistence, framework or outer layer (CLAUDE.md §2).
        AssertNoDependency(Types.InAssembly(LocationDomain),
            [.. DataClients, .. Frameworks, "ShweEain.Location.Application", "ShweEain.Location.Infrastructure", "ShweEain.BuildingBlocks"]);
    }

    [Fact]
    public void Location_application_does_not_depend_on_infrastructure()
    {
        AssertNoDependency(Types.InAssembly(LocationApplication),
            [.. DataClients, .. Frameworks, "ShweEain.Location.Infrastructure", "ShweEain.BuildingBlocks"]);
    }

    [Fact]
    public void Search_does_not_use_the_location_module_directly()
    {
        // Search gets stations through its read model and events, never through the Location module (ADR-0002).
        AssertNoDependency(Types.InAssembly(SearchApi), ["ShweEain.Location"]);
    }

    [Fact]
    public void Building_blocks_do_not_depend_on_hosts_or_services()
    {
        AssertNoDependency(Types.InAssemblies([Hosting, Infrastructure]), HostNamespaces);
    }

    [Fact]
    public void Hosting_building_block_has_no_data_store_clients()
    {
        // Observability and HTTP defaults must stay usable by the gateway, which has no data access.
        AssertNoDependency(Types.InAssembly(Hosting), [.. DataClients, "ShweEain.BuildingBlocks.Infrastructure"]);
    }

    [Fact]
    public void Gateway_has_no_data_store_access()
    {
        AssertNoDependency(Types.InAssembly(Gateway), [.. DataClients, "ShweEain.BuildingBlocks.Infrastructure"]);
    }

    [Fact]
    public void Core_does_not_depend_on_search_and_search_does_not_depend_on_core()
    {
        AssertNoDependency(Types.InAssembly(CoreApi), ["ShweEain.Search", "ShweEain.Gateway"]);
        AssertNoDependency(Types.InAssembly(SearchApi), ["ShweEain.Core", "ShweEain.Gateway"]);
    }

    [Fact]
    public void All_named_types_live_under_the_ShweEain_root_namespace()
    {
        // Top-level-statement Program classes and compiler-generated types have no namespace and are excluded.
        var offenders = new[] { Hosting, Infrastructure, Gateway, CoreApi, SearchApi, LocationDomain, LocationApplication, LocationInfrastructure }
            .SelectMany(a => a.GetTypes())
            .Where(t => t.Namespace is not null && !t.Namespace.StartsWith("ShweEain", StringComparison.Ordinal))
            .Where(t => !t.Name.StartsWith('<') && !t.Namespace!.StartsWith("Microsoft.CodeAnalysis", StringComparison.Ordinal)
                        && !t.Namespace!.StartsWith("System.Text.RegularExpressions.Generated", StringComparison.Ordinal))
            .Select(t => t.FullName)
            .ToList();

        Assert.True(offenders.Count == 0, "Types outside the ShweEain namespace: " + string.Join(", ", offenders));
    }

    [Fact]
    public void Rules_detect_a_real_dependency()
    {
        // Guard against a rule that can never fail: Infrastructure really does use Npgsql.
        var result = Types.InAssembly(Infrastructure).ShouldNot().HaveDependencyOn("Npgsql").GetResult();
        Assert.False(result.IsSuccessful);
    }

    private static void AssertNoDependency(Types types, string[] forbidden)
    {
        var result = types.ShouldNot().HaveDependencyOnAny(forbidden).GetResult();
        Assert.True(result.IsSuccessful,
            "Forbidden dependency in: " + string.Join(", ", result.FailingTypeNames ?? []));
    }
}
