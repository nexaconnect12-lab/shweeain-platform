using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ShweEain.BuildingBlocks.Infrastructure;
using ShweEain.BuildingBlocks.Infrastructure.Messaging;
using ShweEain.Profile.Application;
using ShweEain.Profile.Infrastructure.Persistence;

namespace ShweEain.Profile.Infrastructure;

/// <summary>
/// Registers the Profile module. Requires <c>AddPostgres()</c>. The host must also register
/// <see cref="IListingAdvertiserLookup"/> and any <see cref="IAccountClosureParticipant"/> (Core.Api wires the Listing
/// module, ADR-0011).
/// </summary>
public static class ProfileModule
{
    /// <summary>Account deletions must reach every replica, so they are never parked however often the broker refuses them.</summary>
    public static readonly OutboxDefinition Outbox = new("ProfileOutbox", "profile.outbox", EventExchanges.Profile, NeverParkCondition: "event_type = '" + ProfileEvents.AccountDeleted + "'");

    public static IHostApplicationBuilder AddProfileModule(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddOptions<ProfileOptions>()
            .Bind(builder.Configuration.GetSection(ProfileOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<ProfileOptions>>().Value);
        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.AddProfileDatabase();

        builder.Services.AddScoped<ProfileRepository>();
        builder.Services.AddScoped<IProfileRepository>(sp => sp.GetRequiredService<ProfileRepository>());
        builder.Services.AddScoped<IAdvertiserRepository>(sp => sp.GetRequiredService<ProfileRepository>());
        builder.Services.AddScoped<IDataLinkRepository>(sp => sp.GetRequiredService<ProfileRepository>());
        builder.Services.TryAddSingleton<IAccountDeletionHold, NoAccountDeletionHold>();
        builder.Services.TryAddSingleton<IAccountDeletionNotices, NoAccountDeletionNotices>();
        builder.Services.AddScoped<ShweEain.BuildingBlocks.Infrastructure.Persistence.IPersonalDataSource, ProfilePersonalData>();
        builder.Services.AddScoped<IProfileUnitOfWork, ProfileUnitOfWork>();
        builder.Services.AddScoped<ProfileService>();
        builder.Services.AddScoped<AccountDeletionService>();
        builder.Services.AddScoped<AccountStandingService>();

        // Phase 12: advertiser onboarding. Codes are only logged in Development when asked for; elsewhere no code can be
        // sent until an SMS provider is chosen (D-09).
        builder.Services.AddOptions<AdvertiserOptions>()
            .Bind(builder.Configuration.GetSection(AdvertiserOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<AdvertiserOptions>>().Value);
        builder.Services.TryAddSingleton<IDeclarationCatalog, EmbeddedDeclarationCatalog>();
        if (builder.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("Advertiser:DevelopmentCodeLog"))
        {
            builder.Services.TryAddSingleton<IVerificationCodeSender, DevelopmentLogCodeSender>();
        }
        else
        {
            builder.Services.TryAddSingleton<IVerificationCodeSender, UnavailableCodeSender>();
        }

        // ADR-0033: confirming a WhatsApp number by a message from it. Off until the owner has set up the number.
        builder.Services.AddOptions<WhatsAppOptions>()
            .Bind(builder.Configuration.GetSection(WhatsAppOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<WhatsAppOptions>>().Value);
        builder.Services.AddSingleton<WhatsAppMemory>();
        builder.Services.AddHttpClient<IWhatsAppReplies, CloudApiWhatsAppReplies>((sp, http) =>
            http.Timeout = TimeSpan.FromSeconds(sp.GetRequiredService<WhatsAppOptions>().TimeoutSeconds));
        builder.Services.AddScoped<WhatsAppCheckService>();

        builder.Services.AddScoped<AdvertiserService>();

        var development = builder.Environment.IsDevelopment();
        builder.Services.AddOptions<KeycloakAdminOptions>()
            .Bind(builder.Configuration.GetSection(KeycloakAdminOptions.SectionName))
            .ValidateDataAnnotations()
            .Validate(o => !o.Enabled || o.RequireHttps || development, "KeycloakAdmin:RequireHttps may be false only in Development (the client secret and admin calls would travel unencrypted).")
            .ValidateOnStart();
        builder.Services.TryAddSingleton<KeycloakAdminToken>();
        builder.Services.AddHttpClient<KeycloakIdentityAdmin>((sp, http) =>
            http.Timeout = TimeSpan.FromSeconds(sp.GetRequiredService<IOptions<KeycloakAdminOptions>>().Value.TimeoutSeconds));
        builder.Services.TryAddTransient<IIdentityProviderAdmin>(sp => sp.GetRequiredService<IOptions<KeycloakAdminOptions>>().Value.Enabled
            ? sp.GetRequiredService<KeycloakIdentityAdmin>()
            : new DisabledIdentityProviderAdmin());
        builder.Services.TryAddTransient<IIdentityAccountSwitch>(sp => sp.GetRequiredService<IOptions<KeycloakAdminOptions>>().Value.Enabled
            ? sp.GetRequiredService<KeycloakIdentityAdmin>()
            : new DisabledIdentityProviderAdmin());
        builder.Services.AddHostedService<AccountDeletionWorker>();
        builder.Services.TryAddTransient<IUnconfirmedAccounts>(sp => sp.GetRequiredService<KeycloakIdentityAdmin>());
        builder.Services.AddScoped<UnconfirmedAccountCleanup>();
        builder.Services.AddHostedService<UnconfirmedAccountWorker>();

        return builder;
    }

    /// <summary>Profile operator commands (Core tools): the block republisher for rebuilding Search's replica. Requires <c>AddProfileDatabase()</c>.</summary>
    public static IHostApplicationBuilder AddProfileMaintenance(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.TryAddScoped<ProfileRepository>();
        builder.Services.TryAddScoped<IProfileRepository>(sp => sp.GetRequiredService<ProfileRepository>());
        builder.Services.TryAddScoped<IAdvertiserRepository>(sp => sp.GetRequiredService<ProfileRepository>());
        builder.Services.TryAddScoped<IProfileUnitOfWork, ProfileUnitOfWork>();
        builder.Services.TryAddScoped<ProfileBlockRepublisher>();
        return builder;
    }

    /// <summary>Only the <c>profile</c> schema's DbContext (operator tools: migrations, outbox maintenance). Requires <c>AddPostgres()</c>.</summary>
    public static IHostApplicationBuilder AddProfileDatabase(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddDbContext<ProfileDbContext>((sp, options) =>
        {
            var postgres = sp.GetRequiredService<IOptions<PostgresOptions>>().Value;
            var environment = sp.GetRequiredService<IHostEnvironment>();
            Configure(options, postgres.BuildConnectionString(environment.ApplicationName));
        });
        return builder;
    }

    /// <summary>Runs the outbox relay (<c>profile.outbox</c> → <c>profile.events</c>) unless <c>ProfileOutbox:Enabled</c> is false.</summary>
    public static IHostApplicationBuilder AddProfileOutboxRelay(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.AddOutboxRelay<ProfileDbContext>(Outbox);
    }

    /// <summary>Applies pending migrations of schema <c>profile</c>. Run as the migrator role (see Core tools).</summary>
    public static async Task MigrateProfileDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ProfileDbContext>();
        await db.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
    }

    internal static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(ProfileDbContext.MigrationsHistoryTable, ProfileDbContext.Schema));
}

/// <summary>Completes due account deletions every <see cref="ProfileOptions.DeletionCheckSeconds"/>.</summary>
internal sealed partial class AccountDeletionWorker(IServiceScopeFactory scopes, ProfileOptions options, ILogger<AccountDeletionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.DeletionWorkerEnabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.DeletionCheckSeconds));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var result = await scope.ServiceProvider.GetRequiredService<AccountDeletionService>()
                    .RunAsync((user, ex, attempts) => LogAccountFailed(logger, ex, user, attempts), stoppingToken).ConfigureAwait(false);
                if (result.Deleted > 0 || result.Failed > 0)
                {
                    LogRun(logger, result.Deleted, result.Failed);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
#pragma warning disable CA1031 // The next run retries; the worker must keep running.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogRunFailed(logger, ex);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }

    [LoggerMessage(EventId = 1100, Level = LogLevel.Information, Message = "Account deletion run: {Deleted} deleted, {Failed} failed")]
    private static partial void LogRun(ILogger logger, int deleted, int failed);

    [LoggerMessage(EventId = 1101, Level = LogLevel.Error, Message = "Deleting account {UserId} failed ({Attempts} failed runs so far); retried later with backoff")]
    private static partial void LogAccountFailed(ILogger logger, Exception exception, Guid userId, int attempts);

    [LoggerMessage(EventId = 1102, Level = LogLevel.Error, Message = "Account deletion run failed")]
    private static partial void LogRunFailed(ILogger logger, Exception exception);
}

/// <summary>Deletes registrations nobody confirmed, every <see cref="ProfileOptions.UnconfirmedAccountCheckMinutes"/>.</summary>
internal sealed partial class UnconfirmedAccountWorker(
    IServiceScopeFactory scopes, ProfileOptions options, IOptions<KeycloakAdminOptions> keycloak, TimeProvider clock, ILogger<UnconfirmedAccountWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (options.UnconfirmedAccountDays == 0 || !options.DeletionWorkerEnabled || !keycloak.Value.Enabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(options.UnconfirmedAccountCheckMinutes), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var result = await scope.ServiceProvider.GetRequiredService<UnconfirmedAccountCleanup>()
                    .RunAsync((user, ex) => LogAccountFailed(logger, ex, user), stoppingToken).ConfigureAwait(false);
                if (result.Deleted > 0 || result.Failed > 0)
                {
                    LogRun(logger, result.Deleted, result.Failed);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
#pragma warning disable CA1031 // The next run retries; the worker must keep running.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogRunFailed(logger, ex);
            }
        }
    }

    [LoggerMessage(EventId = 1110, Level = LogLevel.Information, Message = "Unconfirmed registrations: {Deleted} deleted, {Failed} failed")]
    private static partial void LogRun(ILogger logger, int deleted, int failed);

    [LoggerMessage(EventId = 1111, Level = LogLevel.Error, Message = "Deleting the unconfirmed registration {UserId} failed; the next run tries again")]
    private static partial void LogAccountFailed(ILogger logger, Exception exception, Guid userId);

    [LoggerMessage(EventId = 1112, Level = LogLevel.Error, Message = "The clean-up of unconfirmed registrations failed")]
    private static partial void LogRunFailed(ILogger logger, Exception exception);
}

/// <summary>Used only by <c>dotnet ef migrations add</c>; no database connection is opened.</summary>
internal sealed class ProfileDbContextDesignTimeFactory : IDesignTimeDbContextFactory<ProfileDbContext>
{
    public ProfileDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ProfileDbContext>();
        // Port 1 on purpose: design-time tools must never reach a real database (another project may use 5432).
        ProfileModule.Configure(options, "Host=127.0.0.1;Port=1;Database=shweeain;Username=design_time");
        return new ProfileDbContext(options.Options);
    }
}
