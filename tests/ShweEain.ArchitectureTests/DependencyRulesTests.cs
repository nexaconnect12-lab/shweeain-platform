using System.Reflection;
using NetArchTest.Rules;

namespace ShweEain.ArchitectureTests;

/// <summary>
/// Enforces the boundaries in BOUNDED_CONTEXTS.md §4 and ADR-0002 as the solution grows.
/// Phase 03 covers the hosts and building blocks; Phase 06+ adds module rules (Domain has no
/// infrastructure dependencies, no module references another module's internals).
/// </summary>
public sealed class DependencyRulesTests
{
    private static readonly Assembly Hosting = typeof(ShweEain.BuildingBlocks.Hosting.HealthCheckTags).Assembly;
    private static readonly Assembly Infrastructure = typeof(ShweEain.BuildingBlocks.Infrastructure.PostgresOptions).Assembly;
    private static readonly Assembly Gateway = Assembly.Load("ShweEain.Gateway");
    private static readonly Assembly CoreApi = Assembly.Load("ShweEain.Core.Api");
    private static readonly Assembly SearchApi = Assembly.Load("ShweEain.Search.Api");

    private static readonly string[] HostNamespaces = ["ShweEain.Gateway", "ShweEain.Core", "ShweEain.Search"];
    private static readonly string[] DataClients = ["Npgsql", "RabbitMQ.Client", "StackExchange.Redis"];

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
        var offenders = new[] { Hosting, Infrastructure, Gateway, CoreApi, SearchApi }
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
