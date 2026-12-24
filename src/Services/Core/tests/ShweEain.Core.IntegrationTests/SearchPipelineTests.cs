using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using RabbitMQ.Client;
using ShweEain.BuildingBlocks.Infrastructure;
using ShweEain.Listing.Domain;
using ShweEain.Listing.Infrastructure;
using ShweEain.Location.Infrastructure;
using ShweEain.Search.Application;
using static ShweEain.Core.IntegrationTests.ListingTests;

namespace ShweEain.Core.IntegrationTests;

/// <summary>
/// The whole ADR-0005 path: listing command → <c>listing.outbox</c> → relay → RabbitMQ → Search.Indexer → read model,
/// plus dead-lettering of malformed and repeatedly failing messages.
/// </summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class SearchPipelineTests(DatabaseFixture db, RabbitMqFixture rabbit)
{
    private static readonly AdvertiserStanding Owner = new(AdvertiserType.Owner, false, false, true);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private IHost CoreHostWithRelay() => db.CreateModuleHost("shweeain_core", configure: builder =>
    {
        builder.Configuration.AddInMemoryCollection(rabbit.Settings);
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["ListingOutbox:PollIntervalMilliseconds"] = "100" });
        builder.AddRabbitMq();
        builder.AddListingOutboxRelay();
    });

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

    /// <summary>A passive declare of a missing queue closes its channel, so each check uses a throwaway channel.</summary>
    private static async Task<bool> QueueExistsAsync(IConnection connection, string queue)
    {
        await using var probe = await connection.CreateChannelAsync();
        try
        {
            await probe.QueueDeclarePassiveAsync(queue);
            return true;
        }
        catch (RabbitMQ.Client.Exceptions.OperationInterruptedException)
        {
            return false;
        }
    }

    private Task<long> IndexedVersionAsync(Guid id) =>
        db.ScalarAsync<long>("admin", $"SELECT COALESCE((SELECT aggregate_version FROM search.room_listing_index WHERE listing_id = '{id}'), 0)");

    [Fact]
    public async Task The_relay_deletes_rows_a_week_after_they_were_published_and_keeps_unpublished_and_recent_ones()
    {
        var (old, recent) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        await db.ExecuteAsync("admin", $"""
            INSERT INTO listing.outbox (id, event_type, event_version, aggregate_id, aggregate_version, priority, payload, occurred_at, published_at, attempts) VALUES
              ('{old}', 'listing.test', 1, '{old}', 1, 'normal', JSON_OBJECT(), '2026-12-01', '2026-12-09', 1), ('{recent}', 'listing.test', 1, '{recent}', 1, 'normal', JSON_OBJECT(), '2026-12-01', '2026-12-12', 1)
            """);
        using var core = CoreHostWithRelay();
        await core.StartAsync();
        try
        {
            await Eventually(async () => await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM listing.outbox WHERE id = '{old}'") == 0, "the old published row to be deleted");
            Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM listing.outbox WHERE id = '{recent}'"));
        }
        finally
        {
            await core.StopAsync();
        }
    }

    [Fact]
    public async Task Published_paused_and_resumed_listings_reach_the_read_model()
    {
        using var core = CoreHostWithRelay();
        using var search = db.CreateSearchHost(rabbit);
        await search.StartAsync();
        await core.StartAsync();
        try
        {
            var (advertiser, property) = await CreatePropertyAsync(core, "990003", Details(PropertyType.Condo), rooms: 1);
            var id = await DraftAsync(core, advertiser, property.PropertyId, Offer(property.RoomIds[0]));
            await RunAsync(core, s => s.SubmitAsync(advertiser, id, Owner, CancellationToken.None));
            await Eventually(async () => await IndexedVersionAsync(id) == 2, "the published listing in the index");
            Assert.Equal("990003", await db.ScalarAsync<string>("admin", $"SELECT postal_code FROM search.room_listing_index WHERE listing_id = '{id}'"));

            await RunAsync(core, s => s.PauseAsync(advertiser, id, CancellationToken.None));
            await Eventually(async () => await db.ScalarAsync<bool>("admin", $"SELECT deleted FROM search.index_state WHERE listing_id = '{id}'"), "the paused listing to leave the index");
            Assert.Equal(0, await IndexedVersionAsync(id));

            await RunAsync(core, s => s.ResumeAsync(advertiser, id, Owner, CancellationToken.None));
            await Eventually(async () => await IndexedVersionAsync(id) == 4, "the resumed listing back in the index");
            Assert.Equal(0, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM listing.outbox WHERE aggregate_id = '{id}' AND published_at IS NULL"));
        }
        finally
        {
            await core.StopAsync();
            await search.StopAsync();
        }
    }

    [Fact]
    public async Task Location_imports_reach_the_search_replica_and_set_listing_areas_and_distances()
    {
        using var core = db.CreateModuleHost("shweeain_core", configure: builder =>
        {
            builder.Configuration.AddInMemoryCollection(rabbit.Settings);
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ListingOutbox:PollIntervalMilliseconds"] = "100",
                ["LocationOutbox:PollIntervalMilliseconds"] = "100",
            });
            builder.AddRabbitMq();
            builder.AddListingOutboxRelay();
            builder.AddLocationOutboxRelay();
        });
        using var search = db.CreateSearchHost(rabbit);
        await search.StartAsync();
        await core.StartAsync();
        try
        {
            // The events the fixture's import wrote are relayed by the Core runtime role (column grant on location.outbox).
            await Eventually(async () => await db.ScalarAsync<long>("admin", "SELECT count(*) FROM location.outbox WHERE published_at IS NULL") == 0, "the location outbox to drain");
            await Eventually(async () => await db.ScalarAsync<long>("admin", "SELECT count(*) FROM search.postal_point WHERE country_code = 'SG' AND postal_code LIKE '99000_'") == 5, "the postal points in the replica");
            await Eventually(async () => await db.ScalarAsync<long>("admin", "SELECT count(*) FROM search.transit_station_line sl JOIN search.transit_station s USING (station_id) WHERE s.key = 'SYN-STN-CENTRAL'") == 2, "the interchange in the replica");
            Assert.Equal(await db.ScalarAsync<int>("admin", "SELECT id FROM location.area WHERE key = 'SYN-HARBOURSIDE'"),
                await db.ScalarAsync<int>("admin", "SELECT area_id FROM search.postal_point WHERE country_code = 'SG' AND postal_code = '990002'"));
            Assert.Equal(0L, await db.ScalarAsync<long>("admin", "SELECT count(*) FROM location.outbox WHERE published_at IS NULL"));

            // A listing indexed now gets its area from the postal point and its station distances.
            var (advertiser, property) = await CreatePropertyAsync(core, "990002", Details(PropertyType.Condo), rooms: 1);
            var id = await DraftAsync(core, advertiser, property.PropertyId, Offer(property.RoomIds[0]));
            await RunAsync(core, s => s.SubmitAsync(advertiser, id, Owner, CancellationToken.None));
            await Eventually(async () => await IndexedVersionAsync(id) == 2, "the published listing in the index");
            Assert.Equal(await db.ScalarAsync<int>("admin", "SELECT id FROM location.area WHERE key = 'SYN-HARBOURSIDE'"),
                await db.ScalarAsync<int>("admin", $"SELECT area_id FROM search.room_listing_index WHERE listing_id = '{id}'"));
            Assert.True(await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM search.listing_station_distance WHERE listing_id = '{id}'") > 0);
        }
        finally
        {
            await core.StopAsync();
            await search.StopAsync();
        }
    }

    [Fact]
    public async Task Malformed_and_repeatedly_failing_events_are_dead_lettered()
    {
        using var search = db.CreateSearchHost(rabbit);
        await search.StartAsync();
        try
        {
            var factory = new RabbitMqOptions { Host = rabbit.Host, Port = rabbit.Port, VirtualHost = "/", Username = rabbit.Username, Password = rabbit.Password }.CreateConnectionFactory("tests", recover: false);
            await using var connection = await factory.CreateConnectionAsync();
            await using var channel = await connection.CreateChannelAsync(new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true));
            await Eventually(() => QueueExistsAsync(connection, "search.indexer.dlq"), "the indexer topology");

            var malformedId = Guid.CreateVersion7().ToString();
            await channel.BasicPublishAsync("listing.events", "listing.published", mandatory: true, new BasicProperties { MessageId = malformedId }, "{ not json"u8.ToArray());

            // Well-formed JSON outside the contract (unknown price basis): rejected by the snapshot rules, dead-lettered at once.
            var snapshot = SearchReadModelTests.Snapshot("QZ") with { Price = new PriceContract(1000m, "SGD", "per_week", "monthly") };
            var failingId = Guid.CreateVersion7().ToString();
            var body = JsonSerializer.SerializeToUtf8Bytes(new
            {
                EventId = Guid.CreateVersion7(), EventType = "listing.published", EventVersion = 1, OccurredAt = DatabaseFixture.Now,
                AggregateId = snapshot.ListingId, AggregateVersion = 2L, CorrelationId = (string?)null, CountryCode = "QZ", Priority = "normal",
                Data = new { Snapshot = snapshot, Extras = (object?)null },
            }, Web);
            await channel.BasicPublishAsync("listing.events", "listing.published", mandatory: true, new BasicProperties { MessageId = failingId }, body);

            var dead = new Dictionary<string, IReadOnlyBasicProperties>();
            await Eventually(async () =>
            {
                while (await channel.BasicGetAsync("search.indexer.dlq", autoAck: true) is { } message)
                {
                    dead[message.BasicProperties.MessageId ?? string.Empty] = message.BasicProperties;
                }

                return dead.ContainsKey(malformedId) && dead.ContainsKey(failingId);
            }, "both messages in the dead-letter queue");

            Assert.False(dead[malformedId].Headers!.ContainsKey("x-shweeain-retry"));
            Assert.False(dead[failingId].Headers!.ContainsKey("x-shweeain-retry"));
            Assert.StartsWith("invalid:", Encoding.UTF8.GetString((byte[])dead[failingId].Headers!["x-shweeain-error"]!), StringComparison.Ordinal);
        }
        finally
        {
            await search.StopAsync();
        }
    }

    [Fact]
    public async Task Events_that_keep_failing_are_retried_then_dead_lettered()
    {
        var writer = new ThrowingWriter();
        using var search = db.CreateSearchHost(rabbit, services: s => s.Replace(ServiceDescriptor.Singleton<IListingIndexWriter>(writer)));
        await search.StartAsync();
        try
        {
            var factory = new RabbitMqOptions { Host = rabbit.Host, Port = rabbit.Port, VirtualHost = "/", Username = rabbit.Username, Password = rabbit.Password }.CreateConnectionFactory("tests", recover: false);
            await using var connection = await factory.CreateConnectionAsync();
            await using var channel = await connection.CreateChannelAsync(new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true));
            await Eventually(() => QueueExistsAsync(connection, "search.indexer.dlq"), "the indexer topology");

            var snapshot = SearchReadModelTests.Snapshot("QY");
            var id = Guid.CreateVersion7().ToString();
            var body = JsonSerializer.SerializeToUtf8Bytes(new
            {
                EventId = Guid.CreateVersion7(), EventType = "listing.published", EventVersion = 1, OccurredAt = DatabaseFixture.Now,
                AggregateId = snapshot.ListingId, AggregateVersion = 2L, CorrelationId = (string?)null, CountryCode = "QY", Priority = "normal",
                Data = new { Snapshot = snapshot, Extras = (object?)null },
            }, Web);
            await channel.BasicPublishAsync("listing.events", "listing.published", mandatory: true, new BasicProperties { MessageId = id }, body);

            IReadOnlyBasicProperties? dead = null;
            await Eventually(async () =>
            {
                while (await channel.BasicGetAsync("search.indexer.dlq", autoAck: true) is { } message)
                {
                    if (message.BasicProperties.MessageId == id)
                    {
                        dead = message.BasicProperties;
                    }
                }

                return dead is not null;
            }, "the failing message in the dead-letter queue");

            // Two configured retry delays: the first attempt plus two retries, then the dead-letter queue.
            Assert.Equal(3, writer.Attempts);
            Assert.Equal(3, Convert.ToInt32(dead!.Headers!["x-shweeain-retry"], System.Globalization.CultureInfo.InvariantCulture));
            Assert.Equal("InvalidOperationException", Encoding.UTF8.GetString((byte[])dead.Headers!["x-shweeain-error"]!));
        }
        finally
        {
            await search.StopAsync();
        }
    }

    [Fact]
    public async Task Listing_commands_succeed_and_events_wait_in_the_outbox_while_the_broker_is_down()
    {
        using var core = db.CreateModuleHost("shweeain_core", configure: builder =>
        {
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RabbitMq:Host"] = "127.0.0.1", ["RabbitMq:Port"] = "1", ["RabbitMq:VirtualHost"] = "/",
                ["RabbitMq:Username"] = "unused", ["RabbitMq:Password"] = "unused",
                ["ListingOutbox:PollIntervalMilliseconds"] = "100", ["ListingOutbox:MaxBackoffSeconds"] = "1",
            });
            builder.AddRabbitMq();
            builder.AddListingOutboxRelay();
        });
        await core.StartAsync();
        try
        {
            var (advertiser, property) = await CreatePropertyAsync(core, "990005", Details(PropertyType.Condo), rooms: 1);
            var id = await DraftAsync(core, advertiser, property.PropertyId, Offer(property.RoomIds[0]));
            await RunAsync(core, s => s.SubmitAsync(advertiser, id, Owner, CancellationToken.None));
            await Task.Delay(TimeSpan.FromSeconds(2));
            Assert.True(await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM listing.outbox WHERE aggregate_id = '{id}' AND published_at IS NULL") > 0);
        }
        finally
        {
            await core.StopAsync();
        }
    }

    private sealed class ThrowingWriter : IListingIndexWriter
    {
        private int _attempts;

        public int Attempts => Volatile.Read(ref _attempts);

        public Task<IndexOutcome> UpsertAsync(ListingIndexDocument document, long version, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _attempts);
            throw new InvalidOperationException("Synthetic indexing failure.");
        }

        public Task<IndexOutcome> RemoveAsync(Guid listingId, long version, CancellationToken cancellationToken) => throw new InvalidOperationException("Synthetic indexing failure.");
    }
}
