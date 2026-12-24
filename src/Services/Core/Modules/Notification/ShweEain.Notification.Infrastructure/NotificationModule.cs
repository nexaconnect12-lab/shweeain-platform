using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ShweEain.BuildingBlocks.Infrastructure;
using ShweEain.Notification.Application;
using ShweEain.Notification.Infrastructure.Persistence;

namespace ShweEain.Notification.Infrastructure;

/// <summary>
/// Registers the Notification module (Phase 16, ADR-0016), hosted by Core.Api until Messaging.Api exists. Requires
/// <c>AddPostgres()</c>, and <c>AddRabbitMq()</c> when the consumer runs. The port to Profile
/// (<see cref="INotificationMemberDirectory"/>) is registered by the host.
/// </summary>
public static class NotificationModule
{
    public static IHostApplicationBuilder AddNotificationModule(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddNotificationDatabase();
        builder.Services.AddOptions<NotificationOptions>()
            .Bind(builder.Configuration.GetSection(NotificationOptions.SectionName))
            .ValidateDataAnnotations()
            .Validate(o => TimeZoneInfo.TryFindSystemTimeZoneById(o.TimeZone, out _), "Notifications:TimeZone is not a known time zone.")
            .ValidateOnStart();
        builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<NotificationOptions>>().Value);
        builder.Services.AddOptions<PushOptions>()
            .Bind(builder.Configuration.GetSection(PushOptions.SectionName))
            .ValidateDataAnnotations()
            .Validate(o => System.ComponentModel.DataAnnotations.Validator.TryValidateObject(o.Fcm, new(o.Fcm), null, validateAllProperties: true), "Push:Fcm has a value out of range.")
            .Validate(o => !o.Enabled || (!string.IsNullOrEmpty(o.Fcm.ProjectId) && !string.IsNullOrEmpty(o.Fcm.CredentialsFile)),
                "Push:Enabled needs Push:Fcm:ProjectId and Push:Fcm:CredentialsFile.")
            .ValidateOnStart();
        builder.Services.TryAddSingleton(TimeProvider.System);

        builder.Services.AddScoped<INotificationRepository, NotificationRepository>();
        builder.Services.AddScoped<ShweEain.BuildingBlocks.Infrastructure.Persistence.IPersonalDataSource, NotificationPersonalData>();
        builder.Services.AddScoped<INotificationUnitOfWork, NotificationUnitOfWork>();
        builder.Services.AddScoped<NotificationService>();
        builder.Services.AddScoped<PushDispatcher>();
        // The sender is a singleton holding one client; recycling pooled connections keeps DNS changes visible.
        builder.Services.AddHttpClient(nameof(FcmPushSender))
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) });
        builder.Services.TryAddSingleton<IPushSender>(CreateSender);

        if (builder.Configuration.GetValue("Notifications:ConsumerEnabled", true))
        {
            builder.Services.AddHostedService<NotificationEventConsumer>();
        }

        if (builder.Configuration.GetValue("Notifications:DispatcherEnabled", true))
        {
            builder.Services.AddHostedService<PushDispatcherService>();
        }

        return builder;
    }

    /// <summary>Only the database context (migrations, tools): no workers, no push sender.</summary>
    public static IHostApplicationBuilder AddNotificationDatabase(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (builder.Services.Any(d => d.ServiceType == typeof(NotificationDbContext)))
        {
            return builder;
        }

        builder.Services.AddDbContext<NotificationDbContext>((sp, options) =>
        {
            var postgres = sp.GetRequiredService<IOptions<PostgresOptions>>().Value;
            var environment = sp.GetRequiredService<IHostEnvironment>();
            Configure(options, postgres.BuildConnectionString(environment.ApplicationName));
        });
        return builder;
    }

    /// <summary>Applies pending migrations of schema <c>notification</c>. Run as the migrator role (see Core tools).</summary>
    public static async Task MigrateNotificationDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<NotificationDbContext>().Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
    }

    internal static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql =>
        {
            npgsql.MigrationsHistoryTable(NotificationDbContext.MigrationsHistoryTable, NotificationDbContext.Schema);
            npgsql.EnableRetryOnFailure(3);
        });

    private static IPushSender CreateSender(IServiceProvider sp)
    {
        var push = sp.GetRequiredService<IOptions<PushOptions>>().Value;
        if (!push.Enabled)
        {
            return new DisabledPushSender();
        }

        var key = JsonSerializer.Deserialize<ServiceAccountKey>(File.ReadAllText(push.Fcm.CredentialsFile!))
            ?? throw new InvalidOperationException("Push:Fcm:CredentialsFile is not a service-account key.");
        var http = sp.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(FcmPushSender));
        http.Timeout = TimeSpan.FromSeconds(push.Fcm.TimeoutSeconds);
        return new FcmPushSender(http, key, push.Fcm.ProjectId!, sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<FcmPushSender>>());
    }
}

/// <summary>Used only by <c>dotnet ef migrations add</c>; no database connection is opened.</summary>
internal sealed class NotificationDbContextDesignTimeFactory : IDesignTimeDbContextFactory<NotificationDbContext>
{
    public NotificationDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<NotificationDbContext>();
        // Port 1 on purpose: design-time tools must never reach a real database.
        NotificationModule.Configure(options, "Host=127.0.0.1;Port=1;Database=shweeain;Username=design_time");
        return new NotificationDbContext(options.Options);
    }
}
