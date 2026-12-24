using Amazon.Runtime;
using Amazon.S3;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ShweEain.BuildingBlocks.Infrastructure;
using ShweEain.Media.Application;
using ShweEain.Media.Infrastructure.Persistence;

namespace ShweEain.Media.Infrastructure;

/// <summary>Registers the Media module (Phase 13, ADR-0013). Requires <c>AddPostgres()</c>.</summary>
public static class MediaModule
{
    public static IHostApplicationBuilder AddMediaModule(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddOptions<MediaOptions>()
            .Bind(builder.Configuration.GetSection(MediaOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<MediaOptions>>().Value);
        builder.Services.TryAddSingleton(TimeProvider.System);

        builder.Services.AddDbContext<MediaDbContext>((sp, options) =>
        {
            var postgres = sp.GetRequiredService<IOptions<PostgresOptions>>().Value;
            var environment = sp.GetRequiredService<IHostEnvironment>();
            Configure(options, postgres.BuildConnectionString(environment.ApplicationName));
        });

        var s3 = builder.Configuration.GetSection(S3StorageOptions.SectionName).Get<S3StorageOptions>() ?? new S3StorageOptions();
        builder.Services.AddSingleton(s3);
        if (s3.IsConfigured)
        {
            // Photos must not travel unencrypted to a remote store (only Development, or a store on the same machine, may use http).
            if (Uri.TryCreate(s3.ServiceUrl, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttp && !url.IsLoopback && !builder.Environment.IsDevelopment())
            {
                throw new InvalidOperationException("Media:S3:ServiceUrl must use https outside Development.");
            }

            builder.Services.TryAddSingleton<IAmazonS3>(_ => new AmazonS3Client(new BasicAWSCredentials(s3.AccessKey, s3.SecretKey), new AmazonS3Config
            {
                ServiceURL = s3.ServiceUrl,
                AuthenticationRegion = s3.Region,
                ForcePathStyle = s3.ForcePathStyle,
                // Checksums only where S3 requires them: S3-compatible servers differ in what they support.
                RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
                ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED,
                Timeout = TimeSpan.FromSeconds(20),
                MaxErrorRetry = 2,
            }));
            builder.Services.TryAddSingleton<IMediaStorage, S3MediaStorage>();
            if (s3.CreateBucket)
            {
                builder.Services.AddHostedService<MediaBucketInitializer>();
            }
        }
        else
        {
            builder.Services.TryAddSingleton<IMediaStorage, UnavailableMediaStorage>();
        }

        builder.Services.AddSingleton<IImageProcessor, SkiaImageProcessor>();
        builder.Services.AddSingleton<ImageProcessingGate>();
        builder.Services.AddScoped<IMediaRepository, MediaRepository>();
        builder.Services.TryAddScoped<IMediaUsage, NoMediaUsage>();
        builder.Services.AddScoped<MediaService>();
        if (builder.Configuration.GetValue("Media:CleanupEnabled", true))
        {
            builder.Services.AddHostedService<MediaCleanupWorker>();
        }

        return builder;
    }

    /// <summary>Applies pending migrations of schema <c>media</c>. Run as the migrator role (see Core tools).</summary>
    public static async Task MigrateMediaDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<MediaDbContext>().Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
    }

    internal static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(MediaDbContext.MigrationsHistoryTable, MediaDbContext.Schema));
}

/// <summary>Used only by <c>dotnet ef migrations add</c>; no database connection is opened.</summary>
internal sealed class MediaDbContextDesignTimeFactory : IDesignTimeDbContextFactory<MediaDbContext>
{
    public MediaDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<MediaDbContext>();
        // Port 1 on purpose: design-time tools must never reach a real database.
        MediaModule.Configure(options, "Host=127.0.0.1;Port=1;Database=shweeain;Username=design_time");
        return new MediaDbContext(options.Options);
    }
}
