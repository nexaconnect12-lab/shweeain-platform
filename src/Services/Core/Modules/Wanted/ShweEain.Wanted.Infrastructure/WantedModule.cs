using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ShweEain.BuildingBlocks.Infrastructure;
using ShweEain.BuildingBlocks.Infrastructure.Messaging;
using ShweEain.Wanted.Application;
using ShweEain.Wanted.Infrastructure.Persistence;

namespace ShweEain.Wanted.Infrastructure;

/// <summary>
/// Registers the Wanted module (Phase 15, ADR-0015). Requires <c>AddPostgres()</c>. The ports to other contexts
/// (<see cref="IWantedContentScreen"/>, <see cref="IWantedListingDirectory"/>, <see cref="IWantedLocationDirectory"/>,
/// <see cref="IWantedLifestyleCatalog"/>, <see cref="IWantedAmenityCatalog"/>) are registered by the host (Core.Api adapters).
/// </summary>
public static class WantedModule
{
    public static IHostApplicationBuilder AddWantedModule(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddOptions<WantedOptions>()
            .Bind(builder.Configuration.GetSection(WantedOptions.SectionName))
            .ValidateDataAnnotations()
            .Validate(o => o.DistanceOptionsMeters.All(d => d is >= 100 and <= 2000) && o.DistanceOptionsMeters.Contains(o.DefaultStationDistanceMeters),
                "Wanted:DistanceOptionsMeters must be 100–2000 m and include DefaultStationDistanceMeters.")
            .Validate(o => TimeZoneExists(o.TimeZone), "Wanted:TimeZone is not a known time zone.")
            .Validate(o => o.ReviewTerms.All(t => t.Length <= 60) && o.ReviewTerms.Length <= 500, "Wanted:ReviewTerms: at most 500 terms of 60 characters.")
            .ValidateOnStart();
        builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<WantedOptions>>().Value);
        builder.Services.TryAddSingleton(TimeProvider.System);

        builder.AddWantedDatabase();

        builder.Services.AddScoped<IWantedRepository, WantedRepository>();
        builder.Services.AddScoped<ShweEain.BuildingBlocks.Infrastructure.Persistence.IPersonalDataSource, WantedPersonalData>();
        builder.Services.AddScoped<IWantedUnitOfWork, WantedUnitOfWork>();
        builder.Services.AddScoped<WantedService>();
        if (builder.Configuration.GetValue("Wanted:MaintenanceEnabled", true))
        {
            builder.Services.AddHostedService<WantedMaintenanceWorker>();
        }

        return builder;
    }

    /// <summary>
    /// Only the database (for tools that migrate it): no services, ports or workers.
    /// </summary>
    public static IHostApplicationBuilder AddWantedDatabase(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (builder.Services.Any(d => d.ServiceType == typeof(WantedDbContext)))
        {
            return builder;
        }

        builder.Services.AddDbContext<WantedDbContext>((sp, options) =>
        {
            var postgres = sp.GetRequiredService<IOptions<PostgresOptions>>().Value;
            var environment = sp.GetRequiredService<IHostEnvironment>();
            Configure(options, postgres.BuildConnectionString(environment.ApplicationName));
        });
        return builder;
    }

    /// <summary>The outbox of Wanted events (<c>wanted.outbox</c> → <c>wanted.events</c>, ADR-0016).</summary>
    public static readonly OutboxDefinition Outbox = new("WantedOutbox", "wanted.outbox", EventExchanges.Wanted);

    /// <summary>Runs the outbox relay unless <c>WantedOutbox:Enabled</c> is false. Requires <c>AddRabbitMq()</c>.</summary>
    public static IHostApplicationBuilder AddWantedOutboxRelay(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.AddOutboxRelay<WantedDbContext>(Outbox);
    }

    /// <summary>Applies pending migrations of schema <c>wanted</c>. Run as the migrator role (see Core tools).</summary>
    public static async Task MigrateWantedDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<WantedDbContext>().Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
    }

    internal static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql =>
        {
            npgsql.MigrationsHistoryTable(WantedDbContext.MigrationsHistoryTable, WantedDbContext.Schema);
            npgsql.EnableRetryOnFailure(3);
        });

    private static bool TimeZoneExists(string id)
    {
        try
        {
            TimeZoneInfo.FindSystemTimeZoneById(id);
            return true;
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return false;
        }
    }
}

/// <summary>Used only by <c>dotnet ef migrations add</c>; no database connection is opened.</summary>
internal sealed class WantedDbContextDesignTimeFactory : IDesignTimeDbContextFactory<WantedDbContext>
{
    public WantedDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<WantedDbContext>();
        // Port 1 on purpose: design-time tools must never reach a real database.
        WantedModule.Configure(options, "Host=127.0.0.1;Port=1;Database=shweeain;Username=design_time");
        return new WantedDbContext(options.Options);
    }
}
