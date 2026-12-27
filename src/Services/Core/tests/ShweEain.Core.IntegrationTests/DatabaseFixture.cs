using System.Security.Cryptography;
using DotNet.Testcontainers.Configurations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Npgsql;
using ShweEain.BuildingBlocks.Infrastructure;
using ShweEain.Listing.Infrastructure;
using ShweEain.Media.Infrastructure;
using ShweEain.Notification.Infrastructure;
using ShweEain.Messaging.Infrastructure;
using ShweEain.Admin.Infrastructure;
using ShweEain.Ai.Infrastructure;
using ShweEain.Wanted.Infrastructure;
using ShweEain.Reference.Application;
using ShweEain.Reference.Infrastructure;
using ShweEain.Location.Application;
using ShweEain.Location.Infrastructure;
using ShweEain.Location.Infrastructure.Persistence;
using ShweEain.Profile.Infrastructure;
using ShweEain.Search.Infrastructure;
using Testcontainers.PostgreSql;

namespace ShweEain.Core.IntegrationTests;

/// <summary>
/// One PostGIS container per test run, initialised by the scripts in <c>infrastructure/database/init</c> (the same roles,
/// schemas and grants as the local stack). Migrations run as the migrator role acting as <c>shweeain_owner</c>; the
/// synthetic dataset is then imported once. Passwords are random per run and never written anywhere.
/// </summary>
public sealed class DatabaseFixture : IAsyncLifetime
{
    // Same image and digest as infrastructure/docker/docker-compose.yml (PostgreSQL 17.11, PostGIS 3.6.4).
    public const string Image = "postgis/postgis:17-3.6@sha256:1ac10b2551ba84ae05db8e7da477afcd0a3fede99bcb7705da2ee157390cb095";

    /// <summary>Fixed "today" (Singapore): the synthetic station opening in 2030 stays a future station.</summary>
    public static readonly DateTimeOffset Now = new(2026, 12, 17, 2, 0, 0, TimeSpan.Zero);

    private readonly Dictionary<string, string> _passwords = new()
    {
        ["admin"] = NewPassword(),
        ["shweeain_migrator"] = NewPassword(),
        ["shweeain_core"] = NewPassword(),
        ["shweeain_search"] = NewPassword(),
        ["shweeain_search_api"] = NewPassword(),
        ["keycloak"] = NewPassword(),
    };

    private PostgreSqlContainer? _container;

    static DatabaseFixture()
    {
        // Ryuk (Testcontainers' cleanup sidecar) would need another image download; DisposeAsync removes the container.
        TestcontainersSettings.ResourceReaperEnabled = false;
    }

    public ImportResult InitialImport { get; private set; } = null!;

    public ReferenceImportResult InitialReferenceImport { get; private set; } = null!;

    public static string ReferenceDatasetPath => Path.Combine(RepositoryRoot, "data", "seed", "reference", "reference-v3.json");

    public static string RepositoryRoot { get; } = FindRepositoryRoot();

    public static string DatasetPath => Path.Combine(RepositoryRoot, "data", "seed", "location", "synthetic-location-v2.json");

    public string Host => _container!.Hostname;

    public int Port => _container!.GetMappedPublicPort(PostgreSqlBuilder.PostgreSqlPort);

    public string PasswordOf(string role) => _passwords[role];

    public string ConnectionString(string role, string? sessionRole = null)
    {
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = Host,
            Port = Port,
            Database = "shweeain",
            Username = role == "admin" ? "shweeain_admin" : role,
            Password = _passwords[role],
            Pooling = false,
        };
        if (sessionRole is not null)
        {
            builder.Options = $"-c role={sessionRole}";
        }

        return builder.ConnectionString;
    }

    /// <summary>A context connected as the migrator (owner role), as Core tools use it.</summary>
    public LocationDbContext CreateOwnerContext()
    {
        var options = new DbContextOptionsBuilder<LocationDbContext>();
        LocationModule.Configure(options, ConnectionString("shweeain_migrator", "shweeain_owner"));
        return new LocationDbContext(options.Options);
    }

    public async Task<ImportResult> ImportAsync(LocationDataset dataset, string checksum)
    {
        await using var db = CreateOwnerContext();
        var importer = new LocationDatasetImporter(db, new FixedClock(Now));
        return await importer.ImportAsync(dataset, checksum, overwriteEdits: false, CancellationToken.None);
    }

    /// <summary>
    /// A host with the Location, Reference and Listing modules as Core.Api composes them, connected as
    /// <paramref name="role"/> (optionally acting as <paramref name="sessionRole"/>). The reference cache is off so
    /// rules inserted by a test apply at once.
    /// </summary>
    public IHost CreateModuleHost(string role, string? sessionRole = null, TimeProvider? clock = null, Action<HostApplicationBuilder>? configure = null)
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = "Testing", ApplicationName = "integration-tests" });
        // Only the settings below: the output folder holds the appsettings.json of whichever service was built last.
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Postgres:Host"] = Host,
            ["Postgres:Port"] = Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["Postgres:Database"] = "shweeain",
            ["Postgres:Username"] = role,
            ["Postgres:Password"] = _passwords[role],
            ["Postgres:SessionRole"] = sessionRole,
            ["Location:DefaultCountryCode"] = "SG",
            ["Location:NearbyStationRadiusMeters"] = "2000",
            ["Location:NearbyStationLimit"] = "5",
            ["Reference:CacheSeconds"] = "0",
            ["Listing:ValidityDays"] = "30",
            ["Listing:RepostCooldownHours"] = "24",
            ["Listing:ExpiryBatchSize"] = "100",
            ["Wanted:MaintenanceEnabled"] = "false",
        });
        builder.AddPostgres();
        builder.Services.Replace(ServiceDescriptor.Singleton(clock ?? new FixedClock(Now)));
        builder.AddLocationModule();
        builder.AddReferenceModule();
        builder.AddListingModule();
        builder.AddMediaModule();
        builder.AddWantedModule();
        builder.AddNotificationDatabase();
        builder.AddMessagingModule();
        builder.AddAdminDatabase();
        builder.AddAiDatabase();
        builder.AddProfileDatabase();
        builder.AddSearchDatabase();
        configure?.Invoke(builder);
        return builder.Build();
    }

    /// <summary>
    /// A host with the Search module as Search.Api and Search.Indexer compose it, connected as <c>shweeain_search</c>.
    /// The indexer consumer runs only when <paramref name="rabbit"/> is given and the host is started.
    /// </summary>
    public IHost CreateSearchHost(RabbitMqFixture? rabbit = null, TimeProvider? clock = null, IReadOnlyDictionary<string, string?>? settings = null, Action<IServiceCollection>? services = null)
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = "Testing", ApplicationName = "integration-tests-search" });
        // Only the settings below: the output folder holds the appsettings.json of whichever service was built last.
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Postgres:Host"] = Host,
            ["Postgres:Port"] = Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["Postgres:Database"] = "shweeain",
            ["Postgres:Username"] = "shweeain_search",
            ["Postgres:Password"] = _passwords["shweeain_search"],
            ["Search:DefaultCountryCode"] = "SG",
            ["SearchIndexer:Enabled"] = rabbit is null ? "false" : "true",
            ["SearchIndexer:RetryDelaysMilliseconds:0"] = "50",
            ["SearchIndexer:RetryDelaysMilliseconds:1"] = "50",
            ["SearchIndexer:ConnectRetrySeconds"] = "1",
            // Tests run the alert matcher themselves (AlertMatching.RunOnceAsync) unless they turn the service on.
            ["Alerts:MatcherEnabled"] = "false",
            ["AlertOutbox:Enabled"] = rabbit is null ? "false" : "true",
            ["AlertOutbox:PollIntervalMilliseconds"] = "100",
            ["RabbitMq:Host"] = "127.0.0.1",
            ["RabbitMq:Port"] = "1",
            ["RabbitMq:VirtualHost"] = "/",
            ["RabbitMq:Username"] = "unused",
            ["RabbitMq:Password"] = "unused",
        });
        if (rabbit is not null)
        {
            builder.Configuration.AddInMemoryCollection(rabbit.Settings);
        }

        if (settings is not null)
        {
            builder.Configuration.AddInMemoryCollection(settings);
        }

        builder.AddPostgres();
        builder.AddRabbitMq();
        builder.Services.Replace(ServiceDescriptor.Singleton(clock ?? new FixedClock(Now)));
        builder.AddSearchQueries();
        builder.AddSearchAlerts();
        builder.AddSearchIndexer();
        services?.Invoke(builder.Services);
        return builder.Build();
    }

    public async Task ExecuteAsync(string role, string sql, string? sessionRole = null)
    {
        await using var connection = new NpgsqlConnection(ConnectionString(role, sessionRole));
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    public async Task<T> ScalarAsync<T>(string role, string sql)
    {
        await using var connection = new NpgsqlConnection(ConnectionString(role));
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    public async Task InitializeAsync()
    {
        var builder = new PostgreSqlBuilder(Image)
            .WithDatabase("shweeain")
            .WithUsername("shweeain_admin")
            .WithPassword(_passwords["admin"])
            .WithEnvironment("SHWEEAIN_MIGRATOR_PASSWORD", _passwords["shweeain_migrator"])
            .WithEnvironment("SHWEEAIN_CORE_PASSWORD", _passwords["shweeain_core"])
            .WithEnvironment("SHWEEAIN_SEARCH_PASSWORD", _passwords["shweeain_search"])
            .WithEnvironment("SHWEEAIN_SEARCH_API_PASSWORD", _passwords["shweeain_search_api"])
            .WithEnvironment("KEYCLOAK_DB_PASSWORD", _passwords["keycloak"]);

        // Every init script, in name order like the entrypoint (01-init.sh, 02-search-api-role.sh). Mode 0755 so the
        // entrypoint executes each script (as on Linux checkouts) rather than sourcing it.
        foreach (var script in Directory.GetFiles(Path.Combine(RepositoryRoot, "infrastructure", "database", "init"), "*.sh").Order(StringComparer.Ordinal))
        {
            builder = builder.WithResourceMapping(
                File.ReadAllBytes(script),
                DotNet.Testcontainers.Builders.FilePath.Of("/docker-entrypoint-initdb.d/" + Path.GetFileName(script)),
                fileMode: UnixFileModes.UserRead | UnixFileModes.UserWrite | UnixFileModes.UserExecute | UnixFileModes.GroupRead | UnixFileModes.GroupExecute | UnixFileModes.OtherRead | UnixFileModes.OtherExecute);
        }

        _container = builder.Build();
        await _container.StartAsync();

        await using (var db = CreateOwnerContext())
        {
            await db.Database.MigrateAsync();
        }

        var (dataset, checksum) = await LocationDatasetFile.ReadAsync(DatasetPath, CancellationToken.None);
        InitialImport = await ImportAsync(dataset, checksum);

        using var owner = CreateModuleHost("shweeain_migrator", "shweeain_owner");
        await owner.Services.MigrateReferenceDatabaseAsync(CancellationToken.None);
        await owner.Services.MigrateListingDatabaseAsync(CancellationToken.None);
        await owner.Services.MigrateProfileDatabaseAsync(CancellationToken.None);
        await owner.Services.MigrateMediaDatabaseAsync(CancellationToken.None);
        await owner.Services.MigrateWantedDatabaseAsync(CancellationToken.None);
        await owner.Services.MigrateNotificationDatabaseAsync(CancellationToken.None);
        await owner.Services.MigrateMessagingDatabaseAsync(CancellationToken.None);
        await owner.Services.MigrateAdminDatabaseAsync(CancellationToken.None);
        await owner.Services.MigrateAiDatabaseAsync(CancellationToken.None);
        await owner.Services.MigrateSearchDatabaseAsync(CancellationToken.None);
        var (reference, referenceChecksum) = await ReferenceDatasetFile.ReadAsync(ReferenceDatasetPath, CancellationToken.None);
        await using var scope = owner.Services.CreateAsyncScope();
        InitialReferenceImport = await scope.ServiceProvider.GetRequiredService<IReferenceDatasetImporter>().ImportAsync(reference, referenceChecksum, CancellationToken.None);
    }

    public async Task DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    private static string NewPassword() => "test-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "CLAUDE.md")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root (CLAUDE.md) not found.");
    }
}

[CollectionDefinition(Name)]
public sealed class DatabaseTestGroup : ICollectionFixture<DatabaseFixture>, ICollectionFixture<RabbitMqFixture>
{
    public const string Name = "database";
}

public sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

public sealed class MovableClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}
