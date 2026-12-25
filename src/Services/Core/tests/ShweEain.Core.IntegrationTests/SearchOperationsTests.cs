extern alias CoreTools;
extern alias IndexerApi;

using System.Text;
using CoreTools::ShweEain.Core.Tools;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RabbitMQ.Client;
using ShweEain.BuildingBlocks.Infrastructure;
using ShweEain.BuildingBlocks.Infrastructure.Messaging;
using ShweEain.Listing.Application;
using ShweEain.Listing.Domain;
using ShweEain.Listing.Infrastructure;
using ShweEain.Location.Infrastructure;
using ShweEain.Search.Infrastructure;
using static ShweEain.Core.IntegrationTests.ListingTests;

namespace ShweEain.Core.IntegrationTests;

/// <summary>
/// Phase 09 sync operations: reconciliation and rebuild (Core.Tools), relay parking, dead-letter redrive and the
/// station distance radius guard (K-41).
/// </summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class SearchOperationsTests(DatabaseFixture db, RabbitMqFixture rabbit)
{
    private static readonly AdvertiserStanding Owner = new(AdvertiserType.Owner, false, false, true);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);
    private static readonly System.Text.Json.JsonSerializerOptions Web = new(System.Text.Json.JsonSerializerDefaults.Web);

    private IHost CoreHostWithRelays(IReadOnlyDictionary<string, string?>? settings = null) => db.CreateModuleHost("shweeain_core", configure: builder =>
    {
        builder.Configuration.AddInMemoryCollection(rabbit.Settings);
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ListingOutbox:PollIntervalMilliseconds"] = "100",
            ["ListingOutbox:MaxBackoffSeconds"] = "1",
            ["LocationOutbox:PollIntervalMilliseconds"] = "100",
        });
        if (settings is not null)
        {
            builder.Configuration.AddInMemoryCollection(settings);
        }

        builder.AddRabbitMq();
        builder.AddListingOutboxRelay();
        builder.AddLocationOutboxRelay();
    });

    /// <summary>The Core.Tools composition: migrator role acting as the schema owner, with the search maintenance services.</summary>
    private IHost OpsHost() => db.CreateModuleHost("shweeain_migrator", "shweeain_owner", configure: b => b.AddSearchMaintenance());

    private static async Task Eventually(Func<Task<bool>> condition, string what)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(100);
        }

        Assert.Fail($"Timed out waiting for {what}.");
    }

    private Task<long> IndexedVersionAsync(Guid id) =>
        db.ScalarAsync<long>("admin", $"SELECT COALESCE((SELECT aggregate_version FROM search.room_listing_index WHERE listing_id = '{id}'), 0)");

    private Task<long> UnpublishedAsync() =>
        db.ScalarAsync<long>("admin", "SELECT (SELECT count(*) FROM listing.outbox WHERE published_at IS NULL) + (SELECT count(*) FROM location.outbox WHERE published_at IS NULL)");

    /// <summary>The operator command as typed: a mistake ends with exit code 2 and never starts the consumer.</summary>
    [Theory]
    [InlineData("redrive")]
    [InlineData("redrive", "search.indexer", "many")]
    [InlineData("redrive", "someone.elses.queue", "5")]
    public void Redrive_refuses_wrong_arguments(params string[] args)
    {
        var program = typeof(IndexerApi::Program).Assembly.EntryPoint!;
        Assert.Equal(2, program.Invoke(null, [args]));
    }

    [Fact]
    public async Task Reconciliation_finds_lost_and_stale_entries_and_republishing_repairs_them()
    {
        using var core = CoreHostWithRelays();
        using var search = db.CreateSearchHost(rabbit);
        using var ops = OpsHost();
        await search.StartAsync();
        await core.StartAsync();
        try
        {
            var (advertiser, property) = await CreatePropertyAsync(core, "990003", Details(PropertyType.Condo), rooms: 2);
            var lost = await DraftAsync(core, advertiser, property.PropertyId, Offer(property.RoomIds[0]));
            var hidden = await DraftAsync(core, advertiser, property.PropertyId, Offer(property.RoomIds[1]));
            await RunAsync(core, s => s.SubmitAsync(advertiser, lost, Owner, CancellationToken.None));
            await RunAsync(core, s => s.SubmitAsync(advertiser, hidden, Owner, CancellationToken.None));
            await Eventually(async () => await IndexedVersionAsync(lost) == 2 && await IndexedVersionAsync(hidden) == 2, "both listings in the index");
            var draft = await DraftAsync(core, advertiser, property.PropertyId, Offer(property.RoomIds[0]));

            // Simulate lost events: one listing vanished from the index, the other was paused but stayed visible.
            await core.StopAsync();
            await db.ExecuteAsync("admin", $"DELETE FROM search.room_listing_index WHERE listing_id = '{lost}'; DELETE FROM search.index_state WHERE listing_id = '{lost}';");
            await RunAsync(core, s => s.PauseAsync(advertiser, hidden, CancellationToken.None));
            await db.ExecuteAsync("admin", $"UPDATE listing.outbox SET published_at = now() WHERE aggregate_id = '{hidden}' AND published_at IS NULL");

            var plan = await SearchOperations.PlanAsync(ops.Services, CancellationToken.None);
            Assert.Contains(lost, plan.Republish);
            Assert.Contains(hidden, plan.Republish);
            Assert.DoesNotContain(draft, plan.Republish);
            Assert.DoesNotContain(lost, plan.Ahead);

            var result = await SearchOperations.ReconcileAsync(ops.Services, fix: true, CancellationToken.None);
            Assert.True(result.Republished.Written >= 2);
            Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM listing.outbox WHERE aggregate_id = '{lost}' AND event_type = 'listing.snapshot_republished' AND aggregate_version = 2 AND published_at IS NULL"));
            Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM listing.outbox WHERE aggregate_id = '{hidden}' AND event_type = 'listing.hidden_republished' AND aggregate_version = 3 AND published_at IS NULL"));

            using var relay = CoreHostWithRelays();
            await relay.StartAsync();
            try
            {
                await Eventually(async () => await IndexedVersionAsync(lost) == 2, "the lost listing back in the index");
                await Eventually(async () => await db.ScalarAsync<bool>("admin", $"SELECT deleted FROM search.index_state WHERE listing_id = '{hidden}'"), "the paused listing hidden");
                await Eventually(async () => await UnpublishedAsync() == 0, "the outboxes to drain");
            }
            finally
            {
                await relay.StopAsync();
            }

            var after = await SearchOperations.PlanAsync(ops.Services, CancellationToken.None);
            Assert.DoesNotContain(lost, after.Republish);
            Assert.DoesNotContain(hidden, after.Republish);
        }
        finally
        {
            await core.StopAsync();
            await search.StopAsync();
        }
    }

    [Fact]
    public async Task Index_ahead_or_in_another_state_at_the_same_version_is_rewound_and_repaired_and_orphans_are_hidden()
    {
        using var core = CoreHostWithRelays();
        using var search = db.CreateSearchHost(rabbit);
        using var ops = OpsHost();
        await search.StartAsync();
        await core.StartAsync();
        Guid ahead, sameVersion;
        try
        {
            var (advertiser, property) = await CreatePropertyAsync(core, "990004", Details(PropertyType.Condo), rooms: 2);
            ahead = await DraftAsync(core, advertiser, property.PropertyId, Offer(property.RoomIds[0]));
            sameVersion = await DraftAsync(core, advertiser, property.PropertyId, Offer(property.RoomIds[1]));
            await RunAsync(core, s => s.SubmitAsync(advertiser, ahead, Owner, CancellationToken.None));
            await RunAsync(core, s => s.SubmitAsync(advertiser, sameVersion, Owner, CancellationToken.None));
            await Eventually(async () => await IndexedVersionAsync(ahead) == 2 && await IndexedVersionAsync(sameVersion) == 2, "both listings in the index");
            await Eventually(async () => await UnpublishedAsync() == 0, "the outboxes to drain");
        }
        finally
        {
            await core.StopAsync();
        }

        var orphan = Guid.CreateVersion7();
        using (var writerHost = db.CreateSearchHost())
        {
            await using var scope = writerHost.Services.CreateAsyncScope();
            var document = ShweEain.Search.Application.ListingIndexProjection.Build(SearchReadModelTests.Snapshot("QO") with { ListingId = orphan });
            await scope.ServiceProvider.GetRequiredService<ShweEain.Search.Application.IListingIndexWriter>().UpsertAsync(document, 3, CancellationToken.None);
        }

        // A forged event pushed one listing's version ahead; the other was hidden at its current version (a republished
        // event at that version alone would be skipped as stale).
        await db.ExecuteAsync("admin", $"UPDATE search.index_state SET last_version = 102 WHERE listing_id = '{ahead}'");
        await db.ExecuteAsync("admin", $"DELETE FROM search.room_listing_index WHERE listing_id = '{sameVersion}'; UPDATE search.index_state SET deleted = TRUE WHERE listing_id = '{sameVersion}'");

        // Hiding checks the observed version: a stale observation changes nothing.
        await using (var scope = ops.Services.CreateAsyncScope())
        {
            var maintenance = scope.ServiceProvider.GetRequiredService<ShweEain.Search.Application.ISearchIndexMaintenance>();
            Assert.False(await maintenance.RemoveOrphanAsync(new ShweEain.Search.Application.IndexStateEntry(orphan, 2, false), CancellationToken.None));
            Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM search.room_listing_index WHERE listing_id = '{orphan}'"));
        }

        var result = await SearchOperations.ReconcileAsync(ops.Services, fix: true, CancellationToken.None);
        Assert.Contains(ahead, result.Plan.Ahead);
        Assert.Contains(result.Plan.Rewind, r => r.ListingId == ahead && r.SourceVersion == 2);
        Assert.Contains(result.Plan.Rewind, r => r.ListingId == sameVersion && r.SourceVersion == 2);
        Assert.Contains(result.Plan.Orphans, o => o.ListingId == orphan);
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM search.room_listing_index WHERE listing_id = '{orphan}'"));
        Assert.Equal(3L, await db.ScalarAsync<long>("admin", $"SELECT last_version FROM search.index_state WHERE listing_id = '{orphan}' AND deleted"));
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT last_version FROM search.index_state WHERE listing_id = '{ahead}'"));

        using var relay = CoreHostWithRelays();
        await relay.StartAsync();
        try
        {
            await Eventually(async () => await UnpublishedAsync() == 0, "the republished events to drain");
            await Eventually(async () => await IndexedVersionAsync(sameVersion) == 2, "the wrongly hidden listing visible again");
            await Eventually(async () => await db.ScalarAsync<long>("admin", $"SELECT last_version FROM search.index_state WHERE listing_id = '{ahead}' AND NOT deleted") == 2, "the ahead listing back at its source version");
        }
        finally
        {
            await relay.StopAsync();
            await search.StopAsync();
        }

        var after = await SearchOperations.PlanAsync(ops.Services, CancellationToken.None);
        Assert.DoesNotContain(after.Rewind, r => r.ListingId == ahead || r.ListingId == sameVersion);
        Assert.DoesNotContain(after.Republish, id => id == ahead || id == sameVersion);
    }

    [Fact]
    public async Task Rebuild_rewrites_the_read_model_in_place_and_keeps_hidden_listings_hidden()
    {
        using var core = CoreHostWithRelays();
        using var search = db.CreateSearchHost(rabbit);
        using var ops = OpsHost();
        await search.StartAsync();
        await core.StartAsync();
        try
        {
            var (advertiser, property) = await CreatePropertyAsync(core, "990002", Details(PropertyType.Condo), rooms: 2);
            var id = await DraftAsync(core, advertiser, property.PropertyId, Offer(property.RoomIds[0]));
            var paused = await DraftAsync(core, advertiser, property.PropertyId, Offer(property.RoomIds[1]));
            await RunAsync(core, s => s.SubmitAsync(advertiser, id, Owner, CancellationToken.None));
            await RunAsync(core, s => s.SubmitAsync(advertiser, paused, Owner, CancellationToken.None));
            await RunAsync(core, s => s.PauseAsync(advertiser, paused, CancellationToken.None));
            await Eventually(async () => await IndexedVersionAsync(id) == 2, "the listing in the index");
            await Eventually(async () => await db.ScalarAsync<bool>("admin", $"SELECT EXISTS (SELECT 1 FROM search.index_state WHERE listing_id = '{paused}' AND last_version = 3 AND deleted)"), "the paused listing hidden");
            await Eventually(async () => await UnpublishedAsync() == 0, "the outboxes to drain");
            var nonDraft = await db.ScalarAsync<long>("admin", "SELECT count(*) FROM listing.listing WHERE state <> 'draft'");
            var stations = await db.ScalarAsync<long>("admin", "SELECT count(*) FROM location.transit_station");

            var result = await SearchOperations.RebuildAsync(ops.Services, CancellationToken.None);
            Assert.Equal(nonDraft, result.ListingsRepublished + result.ListingsSkipped);
            Assert.True(result.LocationEvents > 0);

            // Search keeps serving during the rebuild: the row is still there before any event is applied.
            Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM search.room_listing_index WHERE listing_id = '{id}'"));

            await Eventually(async () => await UnpublishedAsync() == 0, "the republished events to drain");
            await Eventually(async () => await db.ScalarAsync<long>("admin", $"SELECT last_version FROM search.index_state WHERE listing_id = '{id}'") == 2, "the listing rewritten");
            await Eventually(async () => await db.ScalarAsync<long>("admin", "SELECT count(*) FROM search.transit_station") >= stations, "every station in the replica");
            Assert.Equal(2, await IndexedVersionAsync(id));
            Assert.True(await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM search.listing_station_distance WHERE listing_id = '{id}'") > 0);

            // The hidden listing's tombstone survives, so an older snapshot still queued somewhere cannot show it.
            Assert.True(await db.ScalarAsync<bool>("admin", $"SELECT EXISTS (SELECT 1 FROM search.index_state WHERE listing_id = '{paused}' AND last_version = 3 AND deleted)"));
            await using var scope = search.Services.CreateAsyncScope();
            var old = ShweEain.Search.Application.ListingIndexProjection.Build(SearchReadModelTests.Snapshot("QT") with { ListingId = paused });
            Assert.Equal(ShweEain.Search.Application.IndexOutcome.Stale, await scope.ServiceProvider.GetRequiredService<ShweEain.Search.Application.IListingIndexWriter>().UpsertAsync(old, 2, CancellationToken.None));
            Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM search.room_listing_index WHERE listing_id = '{paused}'"));
        }
        finally
        {
            await core.StopAsync();
            await search.StopAsync();
        }
    }
    [Fact]
    public async Task A_row_the_broker_keeps_refusing_is_parked_so_later_rows_go_out_and_unpark_releases_it()
    {
        var refused = Guid.CreateVersion7();
        var visibility = Guid.CreateVersion7();
        await db.ExecuteAsync("admin", $"""
            INSERT INTO listing.outbox (id, aggregate_id, aggregate_version, event_type, event_version, occurred_at, payload, priority, attempts)
            VALUES ('{refused}', '{Guid.CreateVersion7()}', 1, 'listing.unroutable_test', 1, now() - interval '1 day', '{"{}"}'::jsonb, 'normal', 0)
            """);
        using var core = CoreHostWithRelays(new Dictionary<string, string?> { ["ListingOutbox:MaxAttempts"] = "3", ["ListingOutbox:ParkedCheckSeconds"] = "5" });
        using var search = db.CreateSearchHost(rabbit);
        await search.StartAsync();
        await core.StartAsync();
        try
        {
            await Eventually(async () => await db.ScalarAsync<int>("admin", $"SELECT attempts FROM listing.outbox WHERE id = '{refused}'") == 3, "the refused row to be parked");

            // The row stays at the head of the queue by age, yet a newer listing event goes out.
            var (advertiser, property) = await CreatePropertyAsync(core, "990001", Details(PropertyType.Condo), rooms: 1);
            var id = await DraftAsync(core, advertiser, property.PropertyId, Offer(property.RoomIds[0]));
            await RunAsync(core, s => s.SubmitAsync(advertiser, id, Owner, CancellationToken.None));
            await Eventually(async () => await IndexedVersionAsync(id) == 2, "the later listing in the index");
            Assert.True(await db.ScalarAsync<bool>("admin", $"SELECT published_at IS NULL FROM listing.outbox WHERE id = '{refused}'"));

            using var ops = OpsHost();
            await using var scope = ops.Services.CreateAsyncScope();
            var released = await OutboxMaintenance.UnparkAsync(scope.ServiceProvider.GetRequiredService<ShweEain.Listing.Infrastructure.Persistence.ListingDbContext>(), ListingModule.Outbox, 1, CancellationToken.None);
            Assert.True(released >= 1);
            await Eventually(async () => await db.ScalarAsync<int>("admin", $"SELECT attempts FROM listing.outbox WHERE id = '{refused}'") == 3, "the released row to be tried and parked again");

            // A visibility row is never parked: hiding a listing must not be given up (T-03).
            await db.ExecuteAsync("admin", $"""
                INSERT INTO listing.outbox (id, aggregate_id, aggregate_version, event_type, event_version, occurred_at, payload, priority, attempts)
                VALUES ('{visibility}', '{Guid.CreateVersion7()}', 1, 'listing.unroutable_visibility_test', 1, now() - interval '1 day', '{"{}"}'::jsonb, 'visibility', 0)
                """);
            await Eventually(async () => await db.ScalarAsync<int>("admin", $"SELECT attempts FROM listing.outbox WHERE id = '{visibility}'") > 4, "the visibility row to keep being retried past the limit");
        }
        finally
        {
            await core.StopAsync();
            await search.StopAsync();
            await db.ExecuteAsync("admin", $"DELETE FROM listing.outbox WHERE id IN ('{refused}', '{visibility}')");
        }
    }

    [Fact]
    public async Task Redrive_moves_dead_lettered_messages_back_without_their_retry_headers()
    {
        using var search = db.CreateSearchHost(rabbit);
        await search.StartAsync();
        try
        {
            var factory = new RabbitMqOptions { Host = rabbit.Host, Port = rabbit.Port, VirtualHost = "/", Username = rabbit.Username, Password = rabbit.Password }.CreateConnectionFactory("tests", recover: false);
            await using var connection = await factory.CreateConnectionAsync();
            await using var channel = await connection.CreateChannelAsync(new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true));
            await Eventually(async () =>
            {
                await using var probe = await connection.CreateChannelAsync();
                try
                {
                    await probe.QueueDeclarePassiveAsync("search.indexer.dlq");
                    return true;
                }
                catch (RabbitMQ.Client.Exceptions.OperationInterruptedException)
                {
                    return false;
                }
            }, "the indexer topology");
            await channel.QueuePurgeAsync("search.indexer.dlq");

            // A message that was dead-lettered because the index was broken at the time; it is valid now.
            var snapshot = SearchReadModelTests.Snapshot("QR");
            var body = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new
            {
                EventId = Guid.CreateVersion7(), EventType = "listing.published", EventVersion = 1, OccurredAt = DatabaseFixture.Now,
                AggregateId = snapshot.ListingId, AggregateVersion = 2L, CorrelationId = (string?)null, CountryCode = "QR", Priority = "normal",
                Data = new { Snapshot = snapshot, Extras = (object?)null },
            }, Web);
            var properties = new BasicProperties
            {
                MessageId = Guid.CreateVersion7().ToString(), Type = "listing.published",
                Headers = new Dictionary<string, object?> { ["x-shweeain-retry"] = 3, ["x-shweeain-error"] = Encoding.UTF8.GetBytes("postgres:57P01") },
            };
            await channel.BasicPublishAsync(string.Empty, "search.indexer.dlq", mandatory: true, properties, body);

            await Assert.ThrowsAsync<ArgumentException>(() => SearchIndexerCommands.RedriveAsync(search.Services, "search.unknown", 10, CancellationToken.None));
            Assert.Equal(1, await SearchIndexerCommands.RedriveAsync(search.Services, "search.indexer", 10, CancellationToken.None));
            await Eventually(async () => await IndexedVersionAsync(snapshot.ListingId) == 2, "the redriven listing in the index");
            Assert.Equal(0u, (await channel.QueueDeclarePassiveAsync("search.indexer.dlq")).MessageCount);
        }
        finally
        {
            await search.StopAsync();
        }
    }

    [Fact]
    public async Task The_indexer_recomputes_station_distances_when_its_radius_changes()
    {
        using (var core = CoreHostWithRelays())
        using (var search = db.CreateSearchHost(rabbit))
        {
            await search.StartAsync();
            await core.StartAsync();
            try
            {
                var (advertiser, property) = await CreatePropertyAsync(core, "990002", Details(PropertyType.Condo), rooms: 1);
                var id = await DraftAsync(core, advertiser, property.PropertyId, Offer(property.RoomIds[0]));
                await RunAsync(core, s => s.SubmitAsync(advertiser, id, Owner, CancellationToken.None));
                await Eventually(async () => await IndexedVersionAsync(id) == 2, "the listing in the index");
                await Eventually(async () => await UnpublishedAsync() == 0, "the outboxes to drain");
            }
            finally
            {
                await core.StopAsync();
                await search.StopAsync();
            }
        }

        Assert.Equal("2000", await db.ScalarAsync<string>("admin", "SELECT value FROM search.index_setting WHERE name = 'station_distance_meters'"));
        Assert.True(await db.ScalarAsync<long>("admin", "SELECT count(*) FROM search.listing_station_distance WHERE distance_m > 500") > 0);

        try
        {
            using var smaller = db.CreateSearchHost(rabbit, settings: new Dictionary<string, string?> { ["SearchIndexer:StationDistanceMeters"] = "500" });
            await smaller.StartAsync();
            await Eventually(async () => await db.ScalarAsync<string>("admin", "SELECT value FROM search.index_setting WHERE name = 'station_distance_meters'") == "500", "the new radius recorded");
            // Shrinking records the new radius first, then deletes the rows beyond it in batches.
            await Eventually(async () => await db.ScalarAsync<long>("admin", "SELECT count(*) FROM search.listing_station_distance WHERE distance_m > 500") == 0, "the rows beyond 500 m deleted");
            await smaller.StopAsync();

            // The Search API refuses readiness while it allows more than the recorded radius.
            using var api = db.CreateSearchHost();
            var health = api.Services.GetRequiredService<Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckService>();
            var report = await health.CheckHealthAsync(r => r.Name == "search-station-radius");
            Assert.Equal(Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Unhealthy, report.Status);
        }
        finally
        {
            using var restore = db.CreateSearchHost(rabbit);
            await restore.StartAsync();
            await Eventually(async () => await db.ScalarAsync<string>("admin", "SELECT value FROM search.index_setting WHERE name = 'station_distance_meters'") == "2000", "the default radius restored");
            await restore.StopAsync();
        }

        Assert.True(await db.ScalarAsync<long>("admin", "SELECT count(*) FROM search.listing_station_distance WHERE distance_m > 500") > 0);
    }
}
