using System.Reflection;
using NetArchTest.Rules;

namespace ShweEain.ArchitectureTests;

/// <summary>
/// Enforces the boundaries in BOUNDED_CONTEXTS.md §4 and ADR-0002 as the solution grows.
/// Phase 03 covers the hosts and building blocks; Phase 05 adds the first module (Location): the domain has no
/// framework or persistence dependencies and the application layer does not know the infrastructure. Phase 06 adds
/// Reference and Listing: modules meet only through each other's application layer (BOUNDED_CONTEXTS.md §4).
/// Phase 07 adds the Search application, infrastructure and indexer: Search and Core meet only through events.
/// </summary>
public sealed class DependencyRulesTests
{
    private static readonly Assembly Hosting = typeof(ShweEain.BuildingBlocks.Hosting.HealthCheckTags).Assembly;
    private static readonly Assembly Infrastructure = typeof(ShweEain.BuildingBlocks.Infrastructure.PostgresOptions).Assembly;
    private static readonly Assembly Gateway = Assembly.Load("ShweEain.Gateway");
    private static readonly Assembly CoreApi = Assembly.Load("ShweEain.Core.Api");
    private static readonly Assembly SearchApi = Assembly.Load("ShweEain.Search.Api");
    private static readonly Assembly SearchIndexer = Assembly.Load("ShweEain.Search.Indexer");
    private static readonly Assembly SearchApplication = typeof(ShweEain.Search.Application.SearchService).Assembly;
    private static readonly Assembly SearchInfrastructure = typeof(ShweEain.Search.Infrastructure.SearchModule).Assembly;

    private static readonly Assembly LocationDomain = typeof(ShweEain.Location.Domain.TransitStation).Assembly;
    private static readonly Assembly LocationApplication = typeof(ShweEain.Location.Application.LocationService).Assembly;
    private static readonly Assembly LocationInfrastructure = typeof(ShweEain.Location.Infrastructure.LocationModule).Assembly;

    private static readonly Assembly ReferenceDomain = typeof(ShweEain.Reference.Domain.RegulatoryRule).Assembly;
    private static readonly Assembly ReferenceApplication = typeof(ShweEain.Reference.Application.IReferenceData).Assembly;
    private static readonly Assembly ReferenceInfrastructure = typeof(ShweEain.Reference.Infrastructure.ReferenceModule).Assembly;
    private static readonly Assembly ListingDomain = typeof(ShweEain.Listing.Domain.Listing).Assembly;
    private static readonly Assembly ListingApplication = typeof(ShweEain.Listing.Application.ListingService).Assembly;
    private static readonly Assembly ListingInfrastructure = typeof(ShweEain.Listing.Infrastructure.ListingModule).Assembly;
    private static readonly Assembly ProfileDomain = typeof(ShweEain.Profile.Domain.UserProfile).Assembly;
    private static readonly Assembly ProfileApplication = typeof(ShweEain.Profile.Application.ProfileService).Assembly;
    private static readonly Assembly ProfileInfrastructure = typeof(ShweEain.Profile.Infrastructure.ProfileModule).Assembly;
    private static readonly Assembly MediaDomain = typeof(ShweEain.Media.Domain.MediaAsset).Assembly;
    private static readonly Assembly MediaApplication = typeof(ShweEain.Media.Application.MediaService).Assembly;
    private static readonly Assembly MediaInfrastructure = typeof(ShweEain.Media.Infrastructure.MediaModule).Assembly;
    private static readonly Assembly WantedDomain = typeof(ShweEain.Wanted.Domain.WantedAd).Assembly;
    private static readonly Assembly WantedApplication = typeof(ShweEain.Wanted.Application.WantedService).Assembly;
    private static readonly Assembly WantedInfrastructure = typeof(ShweEain.Wanted.Infrastructure.WantedModule).Assembly;
    private static readonly Assembly NotificationDomain = typeof(ShweEain.Notification.Domain.InboxNotification).Assembly;
    private static readonly Assembly NotificationApplication = typeof(ShweEain.Notification.Application.NotificationService).Assembly;
    private static readonly Assembly NotificationInfrastructure = typeof(ShweEain.Notification.Infrastructure.NotificationModule).Assembly;
    private static readonly Assembly MessagingDomain = typeof(ShweEain.Messaging.Domain.Conversation).Assembly;
    private static readonly Assembly MessagingApplication = typeof(ShweEain.Messaging.Application.MessagingService).Assembly;
    private static readonly Assembly MessagingInfrastructure = typeof(ShweEain.Messaging.Infrastructure.MessagingModule).Assembly;
    private static readonly Assembly AdminDomain = typeof(ShweEain.Admin.Domain.ReportCase).Assembly;
    private static readonly Assembly AdminApplication = typeof(ShweEain.Admin.Application.AdminService).Assembly;
    private static readonly Assembly AdminInfrastructure = typeof(ShweEain.Admin.Infrastructure.AdminModule).Assembly;

    private static readonly Assembly AiDomain = typeof(ShweEain.Ai.Domain.AiRequest).Assembly;
    private static readonly Assembly AiApplication = typeof(ShweEain.Ai.Application.AiTextService).Assembly;
    private static readonly Assembly AiInfrastructure = typeof(ShweEain.Ai.Infrastructure.AiModule).Assembly;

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
    public void Reference_and_listing_domains_depend_on_nothing_but_the_base_library()
    {
        AssertNoDependency(Types.InAssembly(ReferenceDomain),
            [.. DataClients, .. Frameworks, "ShweEain.Reference.Application", "ShweEain.Reference.Infrastructure", "ShweEain.BuildingBlocks", "ShweEain.Listing", "ShweEain.Location"]);
        AssertNoDependency(Types.InAssembly(ListingDomain),
            [.. DataClients, .. Frameworks, "ShweEain.Listing.Application", "ShweEain.Listing.Infrastructure", "ShweEain.BuildingBlocks", "ShweEain.Reference", "ShweEain.Location"]);
    }

    [Fact]
    public void Reference_and_listing_application_layers_know_no_infrastructure_or_other_module()
    {
        AssertNoDependency(Types.InAssembly(ReferenceApplication),
            [.. DataClients, .. Frameworks, "ShweEain.Reference.Infrastructure", "ShweEain.BuildingBlocks", "ShweEain.Listing", "ShweEain.Location"]);
        AssertNoDependency(Types.InAssembly(ListingApplication),
            [.. DataClients, .. Frameworks, "ShweEain.Listing.Infrastructure", "ShweEain.BuildingBlocks", "ShweEain.Reference", "ShweEain.Location"]);
    }

    [Fact]
    public void Listing_reaches_other_modules_only_through_their_application_layer()
    {
        // No access to another module's tables (DbContext) or domain model (BOUNDED_CONTEXTS.md §4 rules 1 and 5).
        AssertNoDependency(Types.InAssembly(ListingInfrastructure),
            ["ShweEain.Reference.Domain", "ShweEain.Reference.Infrastructure", "ShweEain.Location.Domain", "ShweEain.Location.Infrastructure"]);
        AssertNoDependency(Types.InAssemblies([ReferenceInfrastructure, LocationInfrastructure]), ["ShweEain.Listing"]);
    }

    [Fact]
    public void Profile_reaches_listings_only_through_its_own_ports()
    {
        // Account closure and blocks use IListingAdvertiserLookup and IAccountClosureParticipant, implemented by
        // adapters in Core.Api (ADR-0011); the Profile module itself knows no other module.
        AssertNoDependency(Types.InAssembly(ProfileDomain),
            [.. DataClients, .. Frameworks, "ShweEain.Profile.Application", "ShweEain.Profile.Infrastructure", "ShweEain.BuildingBlocks", "ShweEain.Listing", "ShweEain.Reference", "ShweEain.Location"]);
        AssertNoDependency(Types.InAssembly(ProfileApplication),
            [.. DataClients, .. Frameworks, "ShweEain.Profile.Infrastructure", "ShweEain.BuildingBlocks", "ShweEain.Listing", "ShweEain.Reference", "ShweEain.Location"]);
        AssertNoDependency(Types.InAssembly(ProfileInfrastructure), ["ShweEain.Listing", "ShweEain.Reference", "ShweEain.Location", "ShweEain.Search"]);
        AssertNoDependency(Types.InAssemblies([ListingDomain, ListingApplication, ListingInfrastructure, LocationInfrastructure, ReferenceInfrastructure]), ["ShweEain.Profile"]);
        AssertNoDependency(Types.InAssemblies([SearchApi, SearchIndexer, SearchApplication, SearchInfrastructure]), ["ShweEain.Profile"]);
    }

    [Fact]
    public void Notification_knows_no_other_module_and_no_module_knows_notification()
    {
        // Notification reaches Profile only through its port, with the adapter in Core.Api (ADR-0016); it reads events
        // from Search and Listing as JSON, never their types. Its domain and application layers know no framework.
        string[] others = ["ShweEain.Listing", "ShweEain.Profile", "ShweEain.Location", "ShweEain.Reference", "ShweEain.Media", "ShweEain.Search", "ShweEain.Wanted", "ShweEain.Messaging"];
        AssertNoDependency(Types.InAssembly(NotificationDomain),
            [.. DataClients, .. Frameworks, .. others, "ShweEain.Notification.Application", "ShweEain.Notification.Infrastructure", "ShweEain.BuildingBlocks"]);
        AssertNoDependency(Types.InAssembly(NotificationApplication), [.. DataClients, .. Frameworks, .. others, "ShweEain.Notification.Infrastructure", "ShweEain.BuildingBlocks"]);
        AssertNoDependency(Types.InAssembly(NotificationInfrastructure), others);
        AssertNoDependency(
            Types.InAssemblies([ListingDomain, ListingApplication, ListingInfrastructure, ProfileDomain, ProfileApplication, ProfileInfrastructure,
                LocationDomain, LocationApplication, LocationInfrastructure, ReferenceDomain, ReferenceApplication, ReferenceInfrastructure,
                MediaDomain, MediaApplication, MediaInfrastructure, WantedDomain, WantedApplication, WantedInfrastructure,
                AdminDomain, AdminApplication, AdminInfrastructure,
                SearchApi, SearchIndexer, SearchApplication, SearchInfrastructure]),
            ["ShweEain.Notification"]);
    }

    [Fact]
    public void Messaging_knows_no_other_module_and_no_module_knows_messaging()
    {
        // Messaging reaches Listing, Wanted and Profile only through its ports, with adapters in Core.Api (ADR-0017);
        // Notification reads its event as JSON. Its domain and application layers know no framework.
        string[] others = ["ShweEain.Listing", "ShweEain.Profile", "ShweEain.Location", "ShweEain.Reference", "ShweEain.Media", "ShweEain.Search", "ShweEain.Wanted", "ShweEain.Notification"];
        AssertNoDependency(Types.InAssembly(MessagingDomain),
            [.. DataClients, .. Frameworks, .. others, "ShweEain.Messaging.Application", "ShweEain.Messaging.Infrastructure", "ShweEain.BuildingBlocks"]);
        AssertNoDependency(Types.InAssembly(MessagingApplication), [.. DataClients, .. Frameworks, .. others, "ShweEain.Messaging.Infrastructure", "ShweEain.BuildingBlocks"]);
        AssertNoDependency(Types.InAssembly(MessagingInfrastructure), others);
        AssertNoDependency(
            Types.InAssemblies([ListingDomain, ListingApplication, ListingInfrastructure, ProfileDomain, ProfileApplication, ProfileInfrastructure,
                LocationDomain, LocationApplication, LocationInfrastructure, ReferenceDomain, ReferenceApplication, ReferenceInfrastructure,
                MediaDomain, MediaApplication, MediaInfrastructure, WantedDomain, WantedApplication, WantedInfrastructure,
                NotificationDomain, NotificationApplication, NotificationInfrastructure,
                AdminDomain, AdminApplication, AdminInfrastructure,
                SearchApi, SearchIndexer, SearchApplication, SearchInfrastructure]),
            ["ShweEain.Messaging"]);
    }

    [Fact]
    public void Admin_knows_no_other_module_and_no_module_knows_admin()
    {
        // Admin reaches Listing, Wanted, Profile, Notification and Keycloak only through its ports, with adapters in
        // Core.Api (ADR-0018); it reads Messaging's report event as JSON. Its domain and application know no framework.
        string[] others = ["ShweEain.Listing", "ShweEain.Profile", "ShweEain.Location", "ShweEain.Reference", "ShweEain.Media", "ShweEain.Search", "ShweEain.Wanted", "ShweEain.Notification", "ShweEain.Messaging"];
        AssertNoDependency(Types.InAssembly(AdminDomain),
            [.. DataClients, .. Frameworks, .. others, "ShweEain.Admin.Application", "ShweEain.Admin.Infrastructure", "ShweEain.BuildingBlocks"]);
        AssertNoDependency(Types.InAssembly(AdminApplication), [.. DataClients, .. Frameworks, .. others, "ShweEain.Admin.Infrastructure", "ShweEain.BuildingBlocks"]);
        AssertNoDependency(Types.InAssembly(AdminInfrastructure), others);
        AssertNoDependency(
            Types.InAssemblies([ListingDomain, ListingApplication, ListingInfrastructure, ProfileDomain, ProfileApplication, ProfileInfrastructure,
                LocationDomain, LocationApplication, LocationInfrastructure, ReferenceDomain, ReferenceApplication, ReferenceInfrastructure,
                MediaDomain, MediaApplication, MediaInfrastructure, WantedDomain, WantedApplication, WantedInfrastructure,
                NotificationDomain, NotificationApplication, NotificationInfrastructure, MessagingDomain, MessagingApplication, MessagingInfrastructure,
                SearchApi, SearchIndexer, SearchApplication, SearchInfrastructure]),
            ["ShweEain.Admin"]);
    }

    [Fact]
    public void Ai_knows_no_other_module_and_only_its_infrastructure_knows_the_provider()
    {
        // What an ad says reaches Ai as plain facts through Core.Api (ADR-0027); the provider's SDK stays behind IAiTextProvider.
        string[] others = ["ShweEain.Listing", "ShweEain.Profile", "ShweEain.Location", "ShweEain.Reference", "ShweEain.Media", "ShweEain.Search", "ShweEain.Wanted", "ShweEain.Notification", "ShweEain.Messaging", "ShweEain.Admin"];
        AssertNoDependency(Types.InAssembly(AiDomain), [.. DataClients, .. Frameworks, .. others, "Anthropic", "ShweEain.Ai.Application", "ShweEain.Ai.Infrastructure", "ShweEain.BuildingBlocks"]);
        AssertNoDependency(Types.InAssembly(AiApplication), [.. DataClients, .. Frameworks, .. others, "Anthropic", "ShweEain.Ai.Infrastructure", "ShweEain.BuildingBlocks"]);
        AssertNoDependency(Types.InAssembly(AiInfrastructure), others);
        AssertNoDependency(Types.InAssembly(CoreApi), ["Anthropic"]);
        AssertNoDependency(
            Types.InAssemblies([ListingDomain, ListingApplication, ListingInfrastructure, ProfileDomain, ProfileApplication, ProfileInfrastructure,
                LocationDomain, LocationApplication, LocationInfrastructure, ReferenceDomain, ReferenceApplication, ReferenceInfrastructure,
                MediaDomain, MediaApplication, MediaInfrastructure, WantedDomain, WantedApplication, WantedInfrastructure,
                NotificationDomain, NotificationApplication, NotificationInfrastructure, MessagingDomain, MessagingApplication, MessagingInfrastructure,
                AdminDomain, AdminApplication, AdminInfrastructure, SearchApi, SearchIndexer, SearchApplication, SearchInfrastructure]),
            ["ShweEain.Ai", "Anthropic"]);
    }

    [Fact]
    public void Wanted_knows_no_other_module_and_no_module_knows_wanted()
    {
        // Wanted reaches Listing, Location, Reference and Profile only through its own ports, with adapters in Core.Api
        // (ADR-0015). Its domain and application layers know no framework.
        string[] others = ["ShweEain.Listing", "ShweEain.Profile", "ShweEain.Location", "ShweEain.Reference", "ShweEain.Media", "ShweEain.Search"];
        AssertNoDependency(Types.InAssembly(WantedDomain),
            [.. DataClients, .. Frameworks, .. others, "ShweEain.Wanted.Application", "ShweEain.Wanted.Infrastructure", "ShweEain.BuildingBlocks"]);
        AssertNoDependency(Types.InAssembly(WantedApplication), [.. DataClients, .. Frameworks, .. others, "ShweEain.Wanted.Infrastructure", "ShweEain.BuildingBlocks"]);
        AssertNoDependency(Types.InAssembly(WantedInfrastructure), others);
        AssertNoDependency(
            Types.InAssemblies([ListingDomain, ListingApplication, ListingInfrastructure, ProfileDomain, ProfileApplication, ProfileInfrastructure,
                LocationDomain, LocationApplication, LocationInfrastructure, ReferenceDomain, ReferenceApplication, ReferenceInfrastructure,
                MediaDomain, MediaApplication, MediaInfrastructure, SearchApi, SearchIndexer, SearchApplication, SearchInfrastructure]),
            ["ShweEain.Wanted"]);
    }

    [Fact]
    public void Media_knows_no_other_module_and_no_module_knows_media()
    {
        // Listing and Media meet only through their own ports, with adapters in Core.Api (ADR-0011, ADR-0013). Image
        // decoding (SkiaSharp) and object storage (AWS SDK) stay in Media infrastructure.
        string[] imaging = ["SkiaSharp", "Amazon"];
        AssertNoDependency(Types.InAssembly(MediaDomain),
            [.. DataClients, .. Frameworks, .. imaging, "ShweEain.Media.Application", "ShweEain.Media.Infrastructure", "ShweEain.BuildingBlocks", "ShweEain.Listing", "ShweEain.Profile"]);
        AssertNoDependency(Types.InAssembly(MediaApplication),
            [.. DataClients, .. Frameworks, .. imaging, "ShweEain.Media.Infrastructure", "ShweEain.BuildingBlocks", "ShweEain.Listing", "ShweEain.Profile", "ShweEain.Location", "ShweEain.Reference"]);
        AssertNoDependency(Types.InAssembly(MediaInfrastructure), ["ShweEain.Listing", "ShweEain.Profile", "ShweEain.Location", "ShweEain.Reference", "ShweEain.Search"]);
        AssertNoDependency(Types.InAssemblies([ListingDomain, ListingApplication, ListingInfrastructure, ProfileDomain, ProfileApplication, ProfileInfrastructure]), ["ShweEain.Media", .. imaging]);
        AssertNoDependency(Types.InAssemblies([SearchApi, SearchIndexer, SearchApplication, SearchInfrastructure]), ["ShweEain.Media"]);
    }

    [Fact]
    public void Search_does_not_use_the_location_module_directly()
    {
        // Search gets stations through its read model and events, never through the Location module (ADR-0002).
        AssertNoDependency(Types.InAssemblies([SearchApi, SearchIndexer, SearchApplication, SearchInfrastructure]), ["ShweEain.Location", "ShweEain.Reference", "ShweEain.Listing", "ShweEain.Core"]);
        AssertNoDependency(Types.InAssemblies([ListingDomain, ListingApplication, ListingInfrastructure, LocationInfrastructure, ReferenceInfrastructure]), ["ShweEain.Search"]);
    }

    [Fact]
    public void Search_application_knows_no_infrastructure()
    {
        AssertNoDependency(Types.InAssembly(SearchApplication),
            [.. DataClients, .. Frameworks, "ShweEain.Search.Infrastructure", "ShweEain.BuildingBlocks"]);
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
        var offenders = new[] { Hosting, Infrastructure, Gateway, CoreApi, SearchApi, LocationDomain, LocationApplication, LocationInfrastructure,
                ReferenceDomain, ReferenceApplication, ReferenceInfrastructure, ListingDomain, ListingApplication, ListingInfrastructure,
                ProfileDomain, ProfileApplication, ProfileInfrastructure, MediaDomain, MediaApplication, MediaInfrastructure,
                WantedDomain, WantedApplication, WantedInfrastructure, NotificationDomain, NotificationApplication, NotificationInfrastructure,
                MessagingDomain, MessagingApplication, MessagingInfrastructure, AdminDomain, AdminApplication, AdminInfrastructure, AiDomain, AiApplication, AiInfrastructure,
                SearchIndexer, SearchApplication, SearchInfrastructure }
            .SelectMany(a => a.GetTypes())
            .Where(t => t.Namespace is not null && !t.Namespace.StartsWith("ShweEain", StringComparison.Ordinal))
            .Where(t => !t.Name.StartsWith('<') && !t.Namespace!.StartsWith("Microsoft.CodeAnalysis", StringComparison.Ordinal)
                        && !t.Namespace!.StartsWith("System.Text.RegularExpressions.Generated", StringComparison.Ordinal)
                        && !t.Namespace!.StartsWith("Coverlet.Core.Instrumentation", StringComparison.Ordinal)) // added by coverage runs (CI)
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
