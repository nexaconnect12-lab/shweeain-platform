using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ShweEain.BuildingBlocks.Infrastructure;
using ShweEain.BuildingBlocks.Infrastructure.Messaging;
using ShweEain.Listing.Application;
using ShweEain.Listing.Infrastructure.Persistence;

namespace ShweEain.Listing.Infrastructure;

/// <summary>
/// Registers the Listing module. Requires <c>AddPostgres()</c>, <c>AddLocationModule()</c> and
/// <c>AddReferenceModule()</c>, whose public APIs it uses.
/// </summary>
public static class ListingModule
{
    public static IHostApplicationBuilder AddListingModule(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddOptions<ListingOptions>()
            .Bind(builder.Configuration.GetSection(ListingOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<ListingOptions>>().Value);
        builder.Services.TryAddSingleton(TimeProvider.System);

        builder.Services.AddDbContext<ListingDbContext>((sp, options) =>
        {
            var postgres = sp.GetRequiredService<IOptions<PostgresOptions>>().Value;
            var environment = sp.GetRequiredService<IHostEnvironment>();
            Configure(options, postgres.BuildConnectionString(environment.ApplicationName));
        });

        builder.Services.AddScoped<IListingRepository, ListingRepository>();
        builder.Services.AddScoped<ShweEain.BuildingBlocks.Infrastructure.Persistence.IPersonalDataSource, ListingPersonalData>();
        builder.Services.AddScoped<IListingUnitOfWork, ListingUnitOfWork>();
        builder.Services.AddScoped<ILocationDirectory, LocationDirectory>();
        builder.Services.AddScoped<IListingReferenceData, ListingReferenceData>();
        builder.Services.TryAddScoped<IAdvertiserDirectory, UnknownAdvertiserDirectory>();
        builder.Services.TryAddScoped<IListingMediaDirectory, NoListingMediaDirectory>();
        builder.Services.TryAddSingleton<IListingRetentionHolds, HoldEveryListing>();
        builder.Services.TryAddSingleton<IListingTextScreen, NoTextScreen>();

        // Unit numbers (INV-10). One application name, so every instance reads the same key ring.
        // Key path and certificate protection: UnitNumberKeyRing (K-101).
        UnitNumberKeyRing.Configure(builder.Services.AddDataProtection().SetApplicationName("shweeain-core"), builder.Configuration, builder.Environment);

        builder.Services.AddSingleton<IUnitNumberProtector, DataProtectionUnitNumberProtector>();
        builder.Services.AddScoped<ListingService>();
        builder.Services.AddScoped<ListingModerationService>();
        builder.Services.AddSingleton<ListingStatsRecorder>();
        builder.Services.AddHostedService<ListingStatsFlusher>();
        if (builder.Configuration.GetValue("Listing:MaintenanceEnabled", true))
        {
            builder.Services.AddHostedService<ListingMaintenanceWorker>();
        }

        return builder;
    }

    /// <summary>
    /// Runs the outbox relay (<c>listing.outbox</c> → RabbitMQ) in this process unless <c>ListingOutbox:Enabled</c> is
    /// false. Requires <c>AddRabbitMq()</c> and <c>AddListingModule()</c>.
    /// </summary>
    public static readonly OutboxDefinition Outbox = new("ListingOutbox", "listing.outbox", EventExchanges.Listing, NeverParkCondition: "priority = 'visibility'");

    public static IHostApplicationBuilder AddListingOutboxRelay(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.AddOutboxRelay<ListingDbContext>(Outbox);
    }

    /// <summary>Applies pending migrations of schema <c>listing</c>. Run as the migrator role (see Core tools).</summary>
    public static Task MigrateListingDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        return MigrateAsync(services, cancellationToken);

        static async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken)
        {
            await using var scope = services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ListingDbContext>();
            await db.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    internal static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql =>
        {
            npgsql.UseNetTopologySuite();
            npgsql.MigrationsHistoryTable(ListingDbContext.MigrationsHistoryTable, ListingDbContext.Schema);
            // No EnableRetryOnFailure: a retried write after a lost commit acknowledgement would run twice.
        });
}

/// <summary>Used only by <c>dotnet ef migrations add</c>; no database connection is opened.</summary>
internal sealed class ListingDbContextDesignTimeFactory : IDesignTimeDbContextFactory<ListingDbContext>
{
    public ListingDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ListingDbContext>();
        // Port 1 on purpose: design-time tools must never reach a real database (another project may use 5432).
        ListingModule.Configure(options, "Host=127.0.0.1;Port=1;Database=shweeain;Username=design_time");
        return new ListingDbContext(options.Options);
    }
}
