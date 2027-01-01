using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using ShweEain.BuildingBlocks.Hosting;
using ShweEain.BuildingBlocks.Infrastructure;
using ShweEain.BuildingBlocks.Infrastructure.Messaging;
using ShweEain.Search.Application;
using ShweEain.Search.Infrastructure.Persistence;

namespace ShweEain.Search.Infrastructure;

/// <summary>Pooled connections for the read model's hand-written SQL.</summary>
internal sealed class SearchDataSource(NpgsqlDataSource value) : IAsyncDisposable
{
    public NpgsqlDataSource Value { get; } = value;

    public ValueTask DisposeAsync() => Value.DisposeAsync();
}

/// <summary>Registers the Search read model (schema <c>search</c>). Requires <c>AddPostgres()</c>.</summary>
public static partial class SearchModule
{
    /// <summary>The database context alone, for migrations (Core tools, tests).</summary>
    public static IHostApplicationBuilder AddSearchDatabase(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.AddDbContext<SearchDbContext>((sp, options) =>
        {
            var postgres = sp.GetRequiredService<IOptions<PostgresOptions>>().Value;
            var environment = sp.GetRequiredService<IHostEnvironment>();
            Configure(options, postgres.BuildConnectionString(environment.ApplicationName));
        });
        return builder;
    }

    /// <summary>Reconciliation and rebuild operations (Core.Tools). Requires <see cref="AddSearchDatabase"/>.</summary>
    public static IHostApplicationBuilder AddSearchMaintenance(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddScoped<ISearchIndexMaintenance, SearchIndexMaintenance>();
        return builder;
    }

    /// <summary>The Search API's use cases: filter validation, the SQL read model and signed cursors.</summary>
    public static IHostApplicationBuilder AddSearchQueries(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var ephemeralKeyAllowed = builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing");
        builder.AddSearchReadModel();
        builder.Services.AddOptions<SearchOptions>()
            .Validate(o => string.IsNullOrEmpty(o.CursorSigningKey) ? ephemeralKeyAllowed : DecodeKey(o.CursorSigningKey) is not null, "Search:CursorSigningKey must be base64 of at least 32 bytes (set it in user-secrets or the environment).");
        builder.Services.AddSingleton(sp =>
        {
            var key = DecodeKey(sp.GetRequiredService<SearchOptions>().CursorSigningKey);
            if (key is null)
            {
                LogEphemeralCursorKey(sp.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(SearchModule)));
                key = RandomNumberGenerator.GetBytes(32);
            }

            return new SearchCursorProtector(key);
        });
        builder.Services.AddMetrics();
        builder.Services.AddSingleton<SearchCache>();
        builder.Services.AddSingleton<ISearchReadModel>(sp => ActivatorUtilities.CreateInstance<CachingSearchReadModel>(sp, sp.GetRequiredService<SqlSearchReadModel>()));
        builder.Services.AddSingleton<IListingLookup>(sp => sp.GetRequiredService<SqlSearchReadModel>());
        builder.Services.AddScoped<SearchService>();
        builder.Services.AddOptions<SearchStatisticsOptions>().Bind(builder.Configuration.GetSection(SearchStatisticsOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
        builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<SearchStatisticsOptions>>().Value);
        builder.Services.AddSingleton<SearchStatisticsRecorder>();
        builder.Services.AddSingleton<ISearchStatisticsStore, SqlSearchStatisticsStore>();
        builder.Services.AddSingleton<SearchStatisticsService>();
        builder.Services.AddHostedService<SearchStatisticsWriter>();
        builder.Services.AddSingleton<SqlTransitDirectory>();
        builder.Services.AddSingleton<ITransitDirectory>(sp => ActivatorUtilities.CreateInstance<CachingTransitDirectory>(sp, sp.GetRequiredService<SqlTransitDirectory>()));
        builder.Services.AddHealthChecks()
            .AddCheck<StationDistanceRadiusHealthCheck>("search-station-radius", tags: [HealthCheckTags.Ready])
            .AddCheck<PublicPointGridHealthCheck>("search-public-point-grid", tags: [HealthCheckTags.Ready]);
        builder.Services.AddScoped<TransitService>();
        builder.Services.AddSingleton<SqlSitemapSource>();
        builder.Services.AddSingleton<ISitemapSource>(sp => ActivatorUtilities.CreateInstance<CachingSitemapSource>(sp, sp.GetRequiredService<SqlSitemapSource>()));
        builder.Services.AddScoped<SitemapService>();
        return builder;
    }

    /// <summary>
    /// Saved rooms, saved searches and the requests that fit a listing, for Search.Api (ADR-0016). Requires
    /// <see cref="AddSearchQueries"/>.
    /// </summary>
    public static IHostApplicationBuilder AddSearchAlerts(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddSearchDatabase();
        builder.AddAlertOptions();
        builder.Services.AddScoped<IAlertStore, SqlAlertStore>();
        builder.Services.AddScoped<IWantedMatchQuery, SqlWantedMatchQuery>();
        builder.Services.AddScoped<SavedService>();
        return builder;
    }

    /// <summary>The outbox of <c>alert.matched</c> events (schema <c>alert</c> → exchange <c>alert.events</c>).</summary>
    public static readonly OutboxDefinition AlertOutbox = new("AlertOutbox", "alert.outbox", EventExchanges.Alert, PurgePublished: false);

    private static void AddAlertOptions(this IHostApplicationBuilder builder)
    {
        builder.Services.AddOptions<AlertOptions>()
            .Bind(builder.Configuration.GetSection(AlertOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        builder.Services.TryAddSingleton(sp => sp.GetRequiredService<IOptions<AlertOptions>>().Value);
    }

    /// <summary>
    /// Search options, the pooled data source and the SQL read model: what both Search.Api and the indexer's alert
    /// matcher need (the matcher needs no cursor key).
    /// </summary>
    private static IHostApplicationBuilder AddSearchReadModel(this IHostApplicationBuilder builder)
    {
        if (builder.Services.Any(d => d.ServiceType == typeof(SqlSearchReadModel)))
        {
            return builder;
        }

        builder.Services.AddOptions<SearchOptions>()
            .Bind(builder.Configuration.GetSection(SearchOptions.SectionName))
            .ValidateDataAnnotations()
            .Validate(o => o.Ranking.FreshnessWeight + o.Ranking.CompletenessWeight + o.Ranking.TrustWeight + o.Ranking.ProximityWeight > 0, "Search:Ranking weights must not all be zero.")
            .Validate(o => o.DefaultPageSize <= o.MaxPageSize, "Search:DefaultPageSize must not exceed Search:MaxPageSize.")
            .Validate(o => System.ComponentModel.DataAnnotations.Validator.TryValidateObject(o.Location, new(o.Location), null, validateAllProperties: true), "Search:Location has a value out of range.")
            .Validate(o => LocationOptionsAreConsistent(o.Location), "Search:Location: DefaultStationDistanceMeters must be one of DistanceOptionsMeters, no distance option may exceed MaxStationDistanceMeters, MinPointRadiusMeters must not exceed MaxPointRadiusMeters, MinViewportSpanDegrees must be below MaxViewportSpanDegrees, and TimeZoneId must be a known time zone.")
            .ValidateOnStart();
        builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<SearchOptions>>().Value);
        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.AddSingleton(sp =>
        {
            var postgres = sp.GetRequiredService<IOptions<PostgresOptions>>().Value;
            var environment = sp.GetRequiredService<IHostEnvironment>();
            var search = sp.GetRequiredService<SearchOptions>();
            var connection = new NpgsqlConnectionStringBuilder(postgres.BuildConnectionString(environment.ApplicationName));
            // Every search query is bounded (THREAT_MODEL T-28) and keyword matching uses the configured threshold.
            var threshold = search.KeywordSimilarity.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            // One process per search: spreading one search over several only helps while processors stand idle, and costs
            // about a third of the capacity when many people search at once (K-184).
            connection.Options = $"{connection.Options} -c max_parallel_workers_per_gather=0 -c statement_timeout={search.StatementTimeoutMilliseconds} -c pg_trgm.strict_word_similarity_threshold={threshold}".Trim();
            return new SearchDataSource(NpgsqlDataSource.Create(connection.ConnectionString));
        });
        builder.Services.AddSingleton<SqlSearchReadModel>();
        return builder;
    }

    /// <summary>
    /// Internal consistency of the location limits. Agreement with the indexer's <c>SearchIndexer:StationDistanceMeters</c>
    /// (a separate process) is checked at readiness against the radius the indexer recorded (K-41).
    /// </summary>
    internal static bool LocationOptionsAreConsistent(LocationSearchOptions o) =>
        o.DistanceOptions.Contains(o.DefaultStationDistanceMeters)
        && o.DistanceOptions.All(d => d > 0 && d <= o.MaxStationDistanceMeters)
        && o.MinPointRadiusMeters <= o.MaxPointRadiusMeters
        && o.MinViewportSpanDegrees < o.MaxViewportSpanDegrees
        && TimeZoneInfo.TryFindSystemTimeZoneById(o.TimeZoneId, out _);

    /// <summary>The indexer: listing events from RabbitMQ into the read model. Requires <c>AddRabbitMq()</c>.</summary>
    public static IHostApplicationBuilder AddSearchIndexer(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddSearchDatabase();
        builder.Services.AddOptions<SearchIndexerOptions>()
            .Bind(builder.Configuration.GetSection(SearchIndexerOptions.SectionName))
            .ValidateDataAnnotations()
            .Validate(o => o.RetryDelays.All(d => d is >= 10 and <= 3_600_000), "SearchIndexer:RetryDelaysMilliseconds must be between 10 ms and 1 hour.")
            .ValidateOnStart();
        builder.Services.AddScoped<IListingIndexWriter, ListingIndexWriter>();
        builder.Services.AddScoped<ILocationIndexWriter, LocationIndexWriter>();
        builder.Services.AddScoped<LocationEventProcessor>();
        builder.Services.AddScoped<ListingEventProcessor>();
        builder.Services.AddScoped<IUserBlockWriter, UserBlockWriter>();
        builder.Services.AddScoped<ProfileEventProcessor>();
        builder.Services.AddScoped<IWantedReplicaWriter, WantedReplicaWriter>();
        builder.Services.AddScoped<WantedEventProcessor>();

        // The alert matcher and its outbox relay (ADR-0016). The matcher needs the search options and SQL read model.
        builder.AddSearchReadModel();
        builder.AddAlertOptions();
        builder.Services.AddScoped<AlertMatching>();
        if (builder.Configuration.GetValue("Alerts:MatcherEnabled", true))
        {
            builder.Services.AddHostedService<AlertMatcherService>();
        }

        builder.AddOutboxRelay<SearchDbContext>(AlertOutbox);
        builder.Services.AddSingleton<IndexerStatus>();
        builder.Services.AddHealthChecks().AddCheck<IndexerHealthCheck>("search-indexer", tags: [HealthCheckTags.Ready]);
        builder.Services.AddHostedService<ListingEventConsumer>();
        builder.Services.AddMetrics();
        builder.Services.AddSingleton<IndexerMetrics>();
        builder.Services.AddHostedService<DeadLetterMonitor>();

        return builder;
    }

    /// <summary>Applies pending migrations of schema <c>search</c>. Run as the migrator role (see Core tools).</summary>
    public static async Task MigrateSearchDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SearchDbContext>();
        await db.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
    }

    internal static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql =>
        {
            npgsql.UseNetTopologySuite();
            npgsql.MigrationsHistoryTable(SearchDbContext.MigrationsHistoryTable, SearchDbContext.Schema);
        });

    private static byte[]? DecodeKey(string? base64)
    {
        if (string.IsNullOrEmpty(base64))
        {
            return null;
        }

        var buffer = new byte[base64.Length];
        return Convert.TryFromBase64String(base64, buffer, out var written) && written >= 32 ? buffer[..written] : null;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Search:CursorSigningKey is not set: using a random key for this process (Development/Testing only); cursors break on restart.")]
    private static partial void LogEphemeralCursorKey(ILogger logger);
}

/// <summary>Used only by <c>dotnet ef migrations add</c>; no database connection is opened.</summary>
internal sealed class SearchDbContextDesignTimeFactory : IDesignTimeDbContextFactory<SearchDbContext>
{
    public SearchDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<SearchDbContext>();
        // Port 1 on purpose: design-time tools must never reach a real database (another project may use 5432).
        SearchModule.Configure(options, "Host=127.0.0.1;Port=1;Database=shweeain;Username=design_time");
        return new SearchDbContext(options.Options);
    }
}
