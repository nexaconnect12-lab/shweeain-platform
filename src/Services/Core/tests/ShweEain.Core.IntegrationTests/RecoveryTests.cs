extern alias CoreTools;

using System.Formats.Tar;
using System.Text;
using CoreTools::ShweEain.Core.Tools;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using ShweEain.BuildingBlocks.Infrastructure;
using ShweEain.Listing.Application;
using ShweEain.Media.Application;
using ShweEain.Media.Infrastructure;
using ShweEain.Search.Infrastructure;

namespace ShweEain.Core.IntegrationTests;

/// <summary>
/// The parts of backup and restore that live in Core.Tools (NFR-DR-01, ADR-0021). The scripts around them are tested by
/// <c>scripts/backup/drill.sh --synthetic</c>.
/// </summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class RecoveryTests(DatabaseFixture db, ObjectStorageFixture store) : IClassFixture<ObjectStorageFixture>
{
    [Fact]
    public async Task Replay_knows_every_outbox_table_of_the_database()
    {
        var tables = await db.ScalarAsync<string[]>("admin", "SELECT array_agg(schemaname || '.' || tablename ORDER BY 1) FROM pg_tables WHERE tablename LIKE '%outbox%'");

        Assert.Equal(tables.Order(StringComparer.Ordinal), RecoveryOperations.Outboxes.Select(o => o.Definition.Table).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Replay_sends_only_events_published_since_the_given_time_again()
    {
        // Far in the future, so rows of other tests in this database are never touched.
        var (before, after) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        await db.ExecuteAsync("admin", $"""
            INSERT INTO messaging.outbox (id, event_type, event_version, aggregate_id, aggregate_version, payload, occurred_at, published_at, attempts, priority)
            VALUES ('{before}', 'test.event', 1, '{before}', 1, '{"{}"}', now(), '2100-01-01T00:00Z', 0, 'normal'),
                   ('{after}', 'test.event', 1, '{after}', 1, '{"{}"}', now(), '2100-01-01T02:00Z', 3, 'normal')
            """);
        try
        {
            using var ops = db.CreateModuleHost("shweeain_migrator", "shweeain_owner", configure: b => b.AddSearchMaintenance());
            await using var scope = ops.Services.CreateAsyncScope();

            var result = await RecoveryOperations.ReplayAsync(scope.ServiceProvider, new DateTimeOffset(2100, 1, 1, 1, 0, 0, TimeSpan.Zero), CancellationToken.None);

            Assert.Equal(1, result.Sum(r => r.Events));
            Assert.Equal(1, result.Single(r => r.Name == "messaging").Events);
            Assert.Equal(after, await db.ScalarAsync<Guid>("admin", $"SELECT id FROM messaging.outbox WHERE id IN ('{before}', '{after}') AND published_at IS NULL AND attempts = 0"));
        }
        finally
        {
            await db.ExecuteAsync("admin", $"DELETE FROM messaging.outbox WHERE id IN ('{before}', '{after}')");
        }
    }

    [Fact]
    public async Task Photos_move_to_a_new_store_and_nothing_the_database_does_not_know_comes_along()
    {
        using var source = PhotoHost("dr-source-" + Guid.NewGuid().ToString("N")[..8]);
        using var target = PhotoHost("dr-target-" + Guid.NewGuid().ToString("N")[..8]);
        await EmptyImportAsync(source); // creates the bucket
        await EmptyImportAsync(target);
        var (kept, lost) = (Key(Guid.NewGuid()), Key(Guid.NewGuid()));
        var unknown = Key(Guid.NewGuid());
        await AddRowAsync(kept, 4);
        await AddRowAsync(lost, 4);
        try
        {
            await Storage(source).PutAsync(kept, "good"u8.ToArray(), MediaService.JpegContentType, CancellationToken.None);

            using var archive = new MemoryStream();
            await using (var scope = source.Services.CreateAsyncScope())
            {
                var exported = await scope.ServiceProvider.GetRequiredService<MediaBackup>().ExportAsync(archive, CancellationToken.None);
                Assert.Equal(1, exported.Copied);
                Assert.True(exported.Missing >= 1);
            }

            // A damaged or prepared archive: an unknown photo, a wrong size and a path outside the photos.
            using var mixed = new MemoryStream();
            await using (var writer = new TarWriter(mixed, leaveOpen: true))
            {
                foreach (var (name, text) in new[] { (unknown, "good"), (lost, "too long"), ("../" + kept, "evil"), ("/etc/photo.jpg", "evil") })
                {
                    await writer.WriteEntryAsync(new PaxTarEntry(TarEntryType.RegularFile, name) { DataStream = new MemoryStream(Encoding.UTF8.GetBytes(text)) });
                }
            }

            await using var targetScope = target.Services.CreateAsyncScope();
            var backup = targetScope.ServiceProvider.GetRequiredService<MediaBackup>();
            archive.Position = 0;
            mixed.Position = 0;
            Assert.Equal((1, 0), await CountsAsync(backup, archive));
            Assert.Equal((0, 4), await CountsAsync(backup, mixed));

            await using (var copy = await Storage(target).OpenAsync(kept, CancellationToken.None))
            {
                using var reader = new StreamReader(copy!);
                Assert.Equal("good", await reader.ReadToEndAsync());
            }

            var verified = await backup.VerifyAsync(DateTimeOffset.UtcNow, CancellationToken.None);
            Assert.False(verified.Complete);
            Assert.Contains(lost, verified.Missing);
            Assert.DoesNotContain(kept, verified.Missing);
            Assert.Empty(verified.WrongSize);
        }
        finally
        {
            await RemoveRowAsync(kept);
            await RemoveRowAsync(lost);
        }
    }

    [Fact]
    public async Task Stored_photos_without_a_row_are_found_and_deleted_but_never_new_or_foreign_files()
    {
        using var host = PhotoHost("dr-orphans-" + Guid.NewGuid().ToString("N")[..8]);
        await EmptyImportAsync(host);
        var (known, orphan) = (Key(Guid.NewGuid()), Key(Guid.NewGuid()));
        await AddRowAsync(known, 3);
        try
        {
            foreach (var key in new[] { known, orphan, "photos/notes.txt" })
            {
                await Storage(host).PutAsync(key, [1, 2, 3], MediaService.JpegContentType, CancellationToken.None);
            }

            await using var scope = host.Services.CreateAsyncScope();
            var backup = scope.ServiceProvider.GetRequiredService<MediaBackup>();

            // Just stored: an upload in progress looks the same, so it is left alone.
            Assert.Empty((await backup.VerifyAsync(DateTimeOffset.UtcNow, CancellationToken.None)).Orphans);

            var later = DateTimeOffset.UtcNow + MediaBackup.OrphanMinAge + TimeSpan.FromMinutes(5);
            var orphans = (await backup.VerifyAsync(later, CancellationToken.None)).Orphans;
            Assert.Equal([orphan], orphans);

            // The known photo stays even if it is on the list (its row appeared after the check).
            Assert.Equal(1, await backup.DeleteOrphansAsync([orphan, known], CancellationToken.None));
            Assert.Null(await Storage(host).OpenAsync(orphan, CancellationToken.None));
            await using var kept = await Storage(host).OpenAsync(known, CancellationToken.None);
            Assert.NotNull(kept);
        }
        finally
        {
            await RemoveRowAsync(known);
        }
    }

    [Fact]
    public async Task Unit_numbers_the_key_ring_cannot_decrypt_are_counted()
    {
        using var ops = db.CreateModuleHost("shweeain_migrator", "shweeain_owner", configure: b => b.AddSearchMaintenance());
        await using var scope = ops.Services.CreateAsyncScope();
        // Other tests leave numbers of their own in this database.
        var before = await RecoveryOperations.VerifyUnitNumbersAsync(scope.ServiceProvider, CancellationToken.None);
        var good = Convert.ToHexString(scope.ServiceProvider.GetRequiredService<IUnitNumberProtector>().Protect("05-123"));
        var (readable, foreign, without) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
        await db.ExecuteAsync("admin", $"""
            INSERT INTO listing.listing_draft (id, advertiser_id, data, photo_ids, unit_number_enc, version, created_at, updated_at)
            VALUES ('{readable}', gen_random_uuid(), '{"{}"}', '{"{}"}', '\x{good}', 1, now(), now()),
                   ('{foreign}', gen_random_uuid(), '{"{}"}', '{"{}"}', '\x0102030405', 1, now(), now()),
                   ('{without}', gen_random_uuid(), '{"{}"}', '{"{}"}', NULL, 1, now(), now())
            """);
        try
        {
            var after = await RecoveryOperations.VerifyUnitNumbersAsync(scope.ServiceProvider, CancellationToken.None);

            Assert.Equal((before.Stored + 2, before.Unreadable + 1), after);
        }
        finally
        {
            await db.ExecuteAsync("admin", $"DELETE FROM listing.listing_draft WHERE id IN ('{readable}', '{foreign}', '{without}')");
        }
    }

    private static string Key(Guid id) => $"photos/{id:N}/thumb.jpg";

    private static IMediaStorage Storage(IHost host) => host.Services.GetRequiredService<IMediaStorage>();

    private static async Task<(int Copied, int Skipped)> CountsAsync(MediaBackup backup, Stream archive)
    {
        var result = await backup.ImportAsync(archive, CancellationToken.None);
        return (result.Copied, result.Skipped);
    }

    private static async Task EmptyImportAsync(IHost host)
    {
        using var empty = new MemoryStream(new byte[1024]);
        await using var scope = host.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<MediaBackup>().ImportAsync(empty, CancellationToken.None);
    }

    private Task AddRowAsync(string key, int bytes) => db.ExecuteAsync("admin", $"""
        INSERT INTO media.media_asset (id, owner_id, content_hash, original_bytes, created_at) VALUES ('{key.Split('/')[1]}', gen_random_uuid(), repeat('a', 64), 10, now());
        INSERT INTO media.media_variant (asset_id, name, width, height, bytes, storage_key) VALUES ('{key.Split('/')[1]}', 'thumb', 1, 1, {bytes}, '{key}');
        """);

    private Task RemoveRowAsync(string key) => db.ExecuteAsync("admin", $"DELETE FROM media.media_variant WHERE asset_id = '{key.Split('/')[1]}'; DELETE FROM media.media_asset WHERE id = '{key.Split('/')[1]}'");

    /// <summary>Media as Core.Tools wires it, on its own bucket.</summary>
    private IHost PhotoHost(string bucket)
    {
        var connection = new NpgsqlConnectionStringBuilder(db.ConnectionString("shweeain_migrator"));
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = "Testing" });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Postgres:Host"] = connection.Host,
            ["Postgres:Port"] = connection.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["Postgres:Database"] = connection.Database,
            ["Postgres:Username"] = "shweeain_migrator",
            ["Postgres:Password"] = db.PasswordOf("shweeain_migrator"),
            ["Postgres:SessionRole"] = "shweeain_owner",
            ["Media:CleanupEnabled"] = "false",
            ["Media:S3:ServiceUrl"] = store.ServiceUrl,
            ["Media:S3:AccessKey"] = store.AccessKey,
            ["Media:S3:SecretKey"] = store.SecretKey,
            ["Media:S3:Bucket"] = bucket,
            ["Media:S3:CreateBucket"] = "true",
        });
        builder.AddPostgres();
        builder.AddMediaModule();
        builder.AddMediaBackup();
        return builder.Build();
    }
}
