using System.Security.Cryptography;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ShweEain.Media.Application;
using ShweEain.Media.Infrastructure;

namespace ShweEain.Core.IntegrationTests;

/// <summary>
/// A throwaway MinIO container for the S3 adapter (D-21, ADR-0013). Uses the pinned local-development image and
/// credentials generated for this run only; nothing is read from .env or user secrets.
/// </summary>
public sealed class MinioFixture : IAsyncLifetime
{
    public const string Image = "minio/minio:RELEASE.2025-07-23T15-54-02Z";
    private IContainer? _container;

    public string AccessKey { get; } = "test" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4));

    public string SecretKey { get; } = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

    public string ServiceUrl => $"http://{_container!.Hostname}:{_container.GetMappedPublicPort(9000)}";

    public async Task InitializeAsync()
    {
        TestcontainersSettings.ResourceReaperEnabled = false;
        _container = new ContainerBuilder(Image)
            .WithCommand("server", "/data")
            .WithEnvironment("MINIO_ROOT_USER", AccessKey)
            .WithEnvironment("MINIO_ROOT_PASSWORD", SecretKey)
            .WithPortBinding(9000, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPort(9000).ForPath("/minio/health/live")))
            .Build();
        await _container.StartAsync();
    }

    public async Task DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }
}

/// <summary>The S3 storage adapter against MinIO, wired exactly as Core.Api wires it (AddMediaModule).</summary>
public sealed class MediaStorageTests(MinioFixture minio) : IClassFixture<MinioFixture>
{
    [Fact]
    public async Task Photos_are_stored_read_and_deleted_in_the_bucket_the_module_creates()
    {
        using var host = Build(minio.ServiceUrl, minio.SecretKey, bucket: "media-" + Guid.NewGuid().ToString("N")[..8]);
        await host.StartAsync();
        try
        {
            var storage = host.Services.GetRequiredService<IMediaStorage>();
            var key = $"photos/{Guid.NewGuid():N}/thumb.jpg";
            byte[] content = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4];

            await storage.PutAsync(key, content, MediaService.JpegContentType, CancellationToken.None);
            await using (var read = await storage.OpenAsync(key, CancellationToken.None))
            {
                Assert.NotNull(read);
                using var copy = new MemoryStream();
                await read.CopyToAsync(copy);
                Assert.Equal(content, copy.ToArray());
            }

            Assert.Null(await storage.OpenAsync($"photos/{Guid.NewGuid():N}/thumb.jpg", CancellationToken.None));
            await storage.DeleteAsync([key], CancellationToken.None);
            Assert.Null(await storage.OpenAsync(key, CancellationToken.None));
        }
        finally
        {
            await host.StopAsync();
        }
    }

    [Fact]
    public async Task Wrong_credentials_or_an_unreachable_store_are_reported_as_storage_unavailable()
    {
        using var wrong = Build(minio.ServiceUrl, "not-the-secret", bucket: "media-wrong");
        var storage = wrong.Services.GetRequiredService<IMediaStorage>();
        await Assert.ThrowsAsync<MediaStorageUnavailableException>(() =>
            storage.PutAsync("photos/x/thumb.jpg", [1], MediaService.JpegContentType, CancellationToken.None));

        using var unreachable = Build("http://127.0.0.1:1", minio.SecretKey, bucket: "media-down");
        await Assert.ThrowsAsync<MediaStorageUnavailableException>(() =>
            unreachable.Services.GetRequiredService<IMediaStorage>().OpenAsync("photos/x/thumb.jpg", CancellationToken.None));
    }

    private IHost Build(string serviceUrl, string secretKey, string bucket)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = "Testing" });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Postgres:Host"] = "127.0.0.1",
            ["Postgres:Port"] = "1",
            ["Postgres:Database"] = "unused",
            ["Postgres:Username"] = "unused",
            ["Postgres:Password"] = "unused",
            ["Media:CleanupEnabled"] = "false",
            ["Media:S3:ServiceUrl"] = serviceUrl,
            ["Media:S3:AccessKey"] = minio.AccessKey,
            ["Media:S3:SecretKey"] = secretKey,
            ["Media:S3:Bucket"] = bucket,
            ["Media:S3:ForcePathStyle"] = "true",
            ["Media:S3:CreateBucket"] = "true",
        });
        builder.AddMediaModule();
        return builder.Build();
    }
}
