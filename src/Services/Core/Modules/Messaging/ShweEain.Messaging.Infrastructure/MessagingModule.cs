using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ShweEain.BuildingBlocks.Infrastructure;
using ShweEain.BuildingBlocks.Infrastructure.Messaging;
using ShweEain.Messaging.Application;
using ShweEain.Messaging.Infrastructure.Persistence;

namespace ShweEain.Messaging.Infrastructure;

/// <summary>
/// Registers the Messaging module (Phase 17, ADR-0017). Requires <c>AddPostgres()</c>. The ports to other contexts
/// (<see cref="IMessagingSubjects"/>, <see cref="IMessagingBlocks"/>, <see cref="IMessagingMembers"/>,
/// <see cref="IMessagingContacts"/>) and the live notifier are registered by the host (Core.Api).
/// </summary>
public static class MessagingModule
{
    public static IHostApplicationBuilder AddMessagingModule(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddOptions<MessagingOptions>()
            .Bind(builder.Configuration.GetSection(MessagingOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<MessagingOptions>>().Value);
        builder.Services.TryAddSingleton(TimeProvider.System);

        builder.AddMessagingDatabase();

        builder.Services.AddScoped<IMessagingRepository, MessagingRepository>();
        builder.Services.AddScoped<ShweEain.BuildingBlocks.Infrastructure.Persistence.IPersonalDataSource, MessagingPersonalData>();
        builder.Services.AddScoped<ShweEain.BuildingBlocks.Infrastructure.Persistence.IPersonalDataPages, SentMessagesPersonalData>();
        builder.Services.AddScoped<IMessagingRetention, MessagingRetention>();
        builder.Services.AddScoped<IMessagingUnitOfWork, MessagingUnitOfWork>();
        builder.Services.AddScoped<MessagingService>();
        return builder;
    }

    /// <summary>
    /// Only the database (for tools that migrate it): no services, ports or workers.
    /// </summary>
    public static IHostApplicationBuilder AddMessagingDatabase(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (builder.Services.Any(d => d.ServiceType == typeof(MessagingDbContext)))
        {
            return builder;
        }

        builder.Services.AddDbContext<MessagingDbContext>((sp, options) =>
        {
            var postgres = sp.GetRequiredService<IOptions<PostgresOptions>>().Value;
            var environment = sp.GetRequiredService<IHostEnvironment>();
            Configure(options, postgres.BuildConnectionString(environment.ApplicationName));
        });
        return builder;
    }

    /// <summary>The outbox of Messaging events (<c>messaging.outbox</c> → <c>messaging.events</c>, ADR-0017).</summary>
    public static readonly OutboxDefinition Outbox = new("MessagingOutbox", "messaging.outbox", EventExchanges.Messaging);

    /// <summary>Runs the outbox relay unless <c>MessagingOutbox:Enabled</c> is false. Requires <c>AddRabbitMq()</c>.</summary>
    public static IHostApplicationBuilder AddMessagingOutboxRelay(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.AddOutboxRelay<MessagingDbContext>(Outbox);
    }

    /// <summary>Applies pending migrations of schema <c>messaging</c>. Run as the migrator role (see Core tools).</summary>
    public static async Task MigrateMessagingDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<MessagingDbContext>().Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
    }

    internal static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql =>
        {
            npgsql.MigrationsHistoryTable(MessagingDbContext.MigrationsHistoryTable, MessagingDbContext.Schema);
            npgsql.EnableRetryOnFailure(3);
        });
}

/// <summary>Used only by <c>dotnet ef migrations add</c>; no database connection is opened.</summary>
internal sealed class MessagingDbContextDesignTimeFactory : IDesignTimeDbContextFactory<MessagingDbContext>
{
    public MessagingDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<MessagingDbContext>();
        // Port 1 on purpose: design-time tools must never reach a real database.
        MessagingModule.Configure(options, "Host=127.0.0.1;Port=1;Database=shweeain;Username=design_time");
        return new MessagingDbContext(options.Options);
    }
}
