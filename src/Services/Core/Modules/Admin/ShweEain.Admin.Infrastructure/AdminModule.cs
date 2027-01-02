using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ShweEain.Admin.Application;
using ShweEain.Admin.Infrastructure.Persistence;
using ShweEain.BuildingBlocks.Infrastructure;

namespace ShweEain.Admin.Infrastructure;

/// <summary>The consumer of <c>messaging.report_filed</c> (configuration section <c>AdminEvents</c>).</summary>
public sealed class AdminEventOptions
{
    public const string SectionName = "AdminEvents";

    /// <summary>Off in tests and tools; the reports then reach the queue only through <see cref="AdminService.IngestMessageReportAsync"/>.</summary>
    public bool ConsumerEnabled { get; set; } = true;

    [Required, RegularExpression("^[a-z][a-z0-9_.-]{2,100}$")] public string Queue { get; set; } = "admin.reports";

    [Range(0, 20)] public int MaxDeliveryAttempts { get; set; } = 5;

    [Range(1, 600)] public int RetryDelaySeconds { get; set; } = 30;

    [Range(1024, 1024 * 1024)] public int MaxMessageBytes { get; set; } = 16 * 1024;
}

/// <summary>
/// Registers the Admin module (Phase 20, ADR-0018). Requires <c>AddPostgres()</c>, and <c>AddRabbitMq()</c> when the
/// consumer runs. The ports to other contexts (<see cref="IAdminSubjects"/>, <see cref="IAdminMembers"/>,
/// <see cref="IAdminAccountActions"/>) are registered by the host (Core.Api).
/// </summary>
public static class AdminModule
{
    public static IHostApplicationBuilder AddAdminModule(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddAdminDatabase();
        builder.Services.AddOptions<AdminOptions>()
            .Bind(builder.Configuration.GetSection(AdminOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<AdminOptions>>().Value);
        builder.Services.AddOptions<AdminEventOptions>()
            .Bind(builder.Configuration.GetSection(AdminEventOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<AdminEventOptions>>().Value);
        builder.Services.TryAddSingleton(TimeProvider.System);

        builder.Services.AddScoped<IAdminRepository, AdminRepository>();
        builder.Services.AddScoped<ShweEain.BuildingBlocks.Infrastructure.Persistence.IPersonalDataSource, AdminPersonalData>();
        builder.Services.AddScoped<IAdminUnitOfWork, AdminUnitOfWork>();
        builder.Services.AddScoped<IAppealRepository, AppealRepository>();
        builder.Services.AddScoped<AdminService>();
        builder.Services.AddScoped<AppealService>();
        builder.Services.AddScoped<IFeedbackRepository, FeedbackRepository>();
        builder.Services.AddScoped<FeedbackService>();
        builder.Services.AddScoped<IAppErrorRepository, AppErrorRepository>();
        builder.Services.AddScoped<AppErrorService>();
        builder.Services.AddScoped<IStaffNoticeRepository, StaffNoticeRepository>();
        builder.Services.AddScoped<StaffNoticeService>();

        // Retention and returning suspended people (ADR-0019). Development and tests may run without the key.
        var keyOptional = builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing");
        builder.Services.AddOptions<BlockedIdentityOptions>()
            .Bind(builder.Configuration.GetSection(BlockedIdentityOptions.SectionName))
            .ValidateDataAnnotations()
            .Validate(o => o.Enabled || keyOptional, "BlockedIdentity:Key is required outside Development (user secrets or environment).")
            .ValidateOnStart();
        builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<BlockedIdentityOptions>>().Value);
        builder.Services.AddScoped<IAdminRetention, AdminRetentionStore>();
        builder.Services.AddScoped<BlockedIdentities>();
        builder.Services.AddScoped<AccountScreening>();
        builder.Services.AddScoped<AdminRetentionService>();
        if (builder.Configuration.GetValue($"{AdminEventOptions.SectionName}:{nameof(AdminEventOptions.ConsumerEnabled)}", true))
        {
            builder.Services.AddHostedService<AdminEventConsumer>();
        }

        return builder;
    }

    /// <summary>Only the database context (migrations, tools).</summary>
    public static IHostApplicationBuilder AddAdminDatabase(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (builder.Services.Any(d => d.ServiceType == typeof(AdminDbContext)))
        {
            return builder;
        }

        builder.Services.AddDbContext<AdminDbContext>((sp, options) =>
        {
            var postgres = sp.GetRequiredService<IOptions<PostgresOptions>>().Value;
            var environment = sp.GetRequiredService<IHostEnvironment>();
            Configure(options, postgres.BuildConnectionString(environment.ApplicationName));
        });
        return builder;
    }

    /// <summary>Applies pending migrations of schema <c>admin</c>. Run as the migrator role (see Core tools).</summary>
    public static async Task MigrateAdminDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AdminDbContext>().Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
    }

    internal static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql =>
        {
            npgsql.MigrationsHistoryTable(AdminDbContext.MigrationsHistoryTable, AdminDbContext.Schema);
            npgsql.EnableRetryOnFailure(3);
        });
}

/// <summary>Used only by <c>dotnet ef migrations add</c>; no database connection is opened.</summary>
internal sealed class AdminDbContextDesignTimeFactory : IDesignTimeDbContextFactory<AdminDbContext>
{
    public AdminDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AdminDbContext>();
        // Port 1 on purpose: design-time tools must never reach a real database.
        AdminModule.Configure(options, "Host=127.0.0.1;Port=1;Database=shweeain;Username=design_time");
        return new AdminDbContext(options.Options);
    }
}
