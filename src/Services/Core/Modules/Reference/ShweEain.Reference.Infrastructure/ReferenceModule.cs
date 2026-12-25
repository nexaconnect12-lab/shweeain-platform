using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ShweEain.BuildingBlocks.Infrastructure;
using ShweEain.Reference.Application;
using ShweEain.Reference.Infrastructure.Persistence;

namespace ShweEain.Reference.Infrastructure;

/// <summary>Registers the Reference module. Requires <c>AddPostgres()</c> for the connection settings.</summary>
public static class ReferenceModule
{
    public static IHostApplicationBuilder AddReferenceModule(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddOptions<ReferenceOptions>()
            .Bind(builder.Configuration.GetSection(ReferenceOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<ReferenceOptions>>().Value);
        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<ReferenceCache>();

        builder.Services.AddDbContext<ReferenceDbContext>((sp, options) =>
        {
            var postgres = sp.GetRequiredService<IOptions<PostgresOptions>>().Value;
            var environment = sp.GetRequiredService<IHostEnvironment>();
            Configure(options, postgres.BuildConnectionString(environment.ApplicationName));
        });

        builder.Services.AddScoped<IReferenceStore, ReferenceStore>();
        builder.Services.AddScoped<IReferenceData, ReferenceDataService>();
        builder.Services.AddScoped<IReferenceDatasetImporter, ReferenceDatasetImporter>();
        builder.Services.AddScoped<IAmenityEditor, AmenityEditor>();
        return builder;
    }

    /// <summary>Applies pending migrations of schema <c>reference</c>. Run as the migrator role (see Core tools).</summary>
    public static Task MigrateReferenceDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        return MigrateAsync(services, cancellationToken);

        static async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken)
        {
            await using var scope = services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ReferenceDbContext>();
            await db.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    internal static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql =>
        {
            npgsql.MigrationsHistoryTable(ReferenceDbContext.MigrationsHistoryTable, ReferenceDbContext.Schema);
            npgsql.EnableRetryOnFailure(3);
        });
}

/// <summary>Loads all reference data, untracked, for the module API's cache.</summary>
internal sealed class ReferenceStore(ReferenceDbContext db) : IReferenceStore
{
    public async Task<ReferenceSnapshot> LoadAsync(CancellationToken cancellationToken)
    {
        var categories = await db.AmenityCategories.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        var amenities = await db.Amenities.AsNoTracking().Include(a => a.Category).ToListAsync(cancellationToken).ConfigureAwait(false);
        var rules = await db.RegulatoryRules.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        var lifestyle = await db.LifestyleOptions.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        return new ReferenceSnapshot(categories, amenities, rules, lifestyle);
    }
}

/// <summary>Used only by <c>dotnet ef migrations add</c>; no database connection is opened.</summary>
internal sealed class ReferenceDbContextDesignTimeFactory : IDesignTimeDbContextFactory<ReferenceDbContext>
{
    public ReferenceDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ReferenceDbContext>();
        // Port 1 on purpose: design-time tools must never reach a real database (another project may use 5432).
        ReferenceModule.Configure(options, "Host=127.0.0.1;Port=1;Database=shweeain;Username=design_time");
        return new ReferenceDbContext(options.Options);
    }
}
