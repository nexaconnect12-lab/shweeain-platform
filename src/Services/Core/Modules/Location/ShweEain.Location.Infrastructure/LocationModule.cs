using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ShweEain.BuildingBlocks.Infrastructure;
using ShweEain.BuildingBlocks.Infrastructure.Messaging;
using ShweEain.Location.Application;
using ShweEain.Location.Infrastructure.Persistence;

namespace ShweEain.Location.Infrastructure;

/// <summary>Registers the Location module. Requires <c>AddPostgres()</c> for the connection settings.</summary>
public static class LocationModule
{
    public static IHostApplicationBuilder AddLocationModule(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddOptions<LocationOptions>()
            .Bind(builder.Configuration.GetSection(LocationOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<LocationOptions>>().Value);
        builder.Services.TryAddSingleton(TimeProvider.System);

        builder.Services.AddDbContext<LocationDbContext>((sp, options) =>
        {
            var postgres = sp.GetRequiredService<IOptions<PostgresOptions>>().Value;
            var environment = sp.GetRequiredService<IHostEnvironment>();
            Configure(options, postgres.BuildConnectionString(environment.ApplicationName));
        });

        builder.Services.AddScoped<ILocationQueries, LocationQueries>();
        builder.Services.AddScoped<LocationDatasetImporter>();
        builder.Services.AddScoped<ILocationDatasetImporter>(sp => sp.GetRequiredService<LocationDatasetImporter>());
        builder.Services.AddScoped<ILocationEventPublisher>(sp => sp.GetRequiredService<LocationDatasetImporter>());
        builder.Services.AddScoped<ILocationEditor, LocationEditor>();
        AddAddressSearch(builder);
        builder.Services.AddScoped<LocationService>();
        return builder;
    }

    /// <summary>The OneMap address search. Without an account it knows no addresses.</summary>
    private static void AddAddressSearch(IHostApplicationBuilder builder)
    {
        builder.Services.AddOptions<OneMapOptions>()
            .Bind(builder.Configuration.GetSection(OneMapOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<OneMapOptions>>().Value);
        builder.Services.AddSingleton<OneMapToken>();
        builder.Services.AddHttpClient<OneMapClient>((sp, http) =>
            {
                var options = sp.GetRequiredService<OneMapOptions>();
                http.BaseAddress = options.BaseUrl;
                http.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
                http.MaxResponseContentBufferSize = 1024 * 1024;
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false })
            .RemoveAllLoggers(); // the address of a request holds the postal code
        builder.Services.AddScoped<IAddressSource, OneMapAddressSource>();
    }

    public static readonly OutboxDefinition Outbox = new("LocationOutbox", "location.outbox", EventExchanges.Location, PurgePublished: false);

    /// <summary>
    /// Runs the outbox relay (<c>location.outbox</c> → RabbitMQ) in this process unless <c>LocationOutbox:Enabled</c> is
    /// false. Requires <c>AddRabbitMq()</c> and <c>AddLocationModule()</c>.
    /// </summary>
    public static IHostApplicationBuilder AddLocationOutboxRelay(this IHostApplicationBuilder builder) =>
        builder.AddOutboxRelay<LocationDbContext>(Outbox);

    /// <summary>Applies pending migrations of schema <c>location</c>. Run as the migrator role (see Core tools).</summary>
    public static Task MigrateLocationDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        return MigrateAsync(services, cancellationToken);

        static async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken)
        {
            await using var scope = services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<LocationDbContext>();
            await db.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    internal static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql =>
        {
            npgsql.UseNetTopologySuite();
            npgsql.MigrationsHistoryTable(LocationDbContext.MigrationsHistoryTable, LocationDbContext.Schema);
            npgsql.EnableRetryOnFailure(3);
        });
}

/// <summary>Used only by <c>dotnet ef migrations add</c>; no database connection is opened.</summary>
internal sealed class LocationDbContextDesignTimeFactory : IDesignTimeDbContextFactory<LocationDbContext>
{
    public LocationDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<LocationDbContext>();
        // Port 1 on purpose: design-time tools must never reach a real database (another project may use 5432).
        LocationModule.Configure(options, "Host=127.0.0.1;Port=1;Database=shweeain;Username=design_time");
        return new LocationDbContext(options.Options);
    }
}
