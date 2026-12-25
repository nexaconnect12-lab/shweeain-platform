using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ShweEain.Ai.Application;
using ShweEain.Ai.Infrastructure.Persistence;
using ShweEain.BuildingBlocks.Infrastructure;
using ShweEain.BuildingBlocks.Infrastructure.Persistence;

namespace ShweEain.Ai.Infrastructure;

/// <summary>
/// Registers the AI help module (Phase 18, ADR-0027). Requires <c>AddPostgres()</c>. The limits (<see cref="IAiLimits"/>)
/// and the text screen (<see cref="IAiTextScreen"/>) are registered by the host (Core.Api).
/// </summary>
public static class AiModule
{
    public static IHostApplicationBuilder AddAiModule(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var samplesAllowed = builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing");
        builder.Services.AddOptions<AiOptions>()
            .Bind(builder.Configuration.GetSection(AiOptions.SectionName))
            .ValidateDataAnnotations()
            .Validate(o => o.Provider != AiOptions.SampleProvider || samplesAllowed, "Ai:Provider=Sample is only for Development and Testing.")
            .Validate(o => TimeZoneInfo.TryFindSystemTimeZoneById(o.TimeZone, out _), "Ai:TimeZone is not a known time zone.")
            .ValidateOnStart();
        builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<AiOptions>>().Value);
        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.AddAiDatabase();

        builder.Services.AddSingleton<IAiTextProvider>(sp =>
        {
            var options = sp.GetRequiredService<AiOptions>();
            return options.Provider == AiOptions.SampleProvider ? new SampleTextProvider() : new ClaudeTextProvider(options);
        });
        builder.Services.AddSingleton<AiConcurrency>();
        builder.Services.AddScoped<IAiRequestRepository, AiRequestRepository>();
        builder.Services.AddScoped<IAiUnitOfWork, AiUnitOfWork>();
        builder.Services.AddScoped<IPersonalDataSource, AiPersonalData>();
        builder.Services.AddScoped<AiTextService>();
        return builder;
    }

    /// <summary>Only the database (for tools that migrate it).</summary>
    public static IHostApplicationBuilder AddAiDatabase(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddDbContext<AiDbContext>((sp, options) =>
            Configure(options, sp.GetRequiredService<IOptions<PostgresOptions>>().Value.BuildConnectionString(sp.GetRequiredService<IHostEnvironment>().ApplicationName)));
        return builder;
    }

    /// <summary>
    /// Applies pending migrations of schema <c>ai</c>, as the migrator role. That role may not create schemas: an existing
    /// database needs <c>03-ai-schema.sh</c> once before.
    /// </summary>
    public static async Task MigrateAiDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        await using var scope = services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<AiDbContext>().Database;
        if (!await database.SqlQuery<bool>($"""SELECT to_regnamespace('ai') IS NOT NULL AS "Value" """).SingleAsync(cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidOperationException("Schema ai is missing. Run infrastructure/database/init/03-ai-schema.sh once as the database administrator (infrastructure/docker/README.md), then migrate again.");
        }

        await database.MigrateAsync(cancellationToken).ConfigureAwait(false);
    }

    internal static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql =>
        {
            npgsql.MigrationsHistoryTable(AiDbContext.MigrationsHistoryTable, AiDbContext.Schema);
            npgsql.EnableRetryOnFailure(3);
        });
}

/// <summary>Used only by <c>dotnet ef migrations add</c>; no database connection is opened.</summary>
internal sealed class AiDbContextDesignTimeFactory : IDesignTimeDbContextFactory<AiDbContext>
{
    public AiDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AiDbContext>();
        // Port 1 on purpose: design-time tools must never reach a real database.
        AiModule.Configure(options, "Host=127.0.0.1;Port=1;Database=shweeain;Username=design_time");
        return new AiDbContext(options.Options);
    }
}
