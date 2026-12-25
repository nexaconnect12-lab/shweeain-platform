using System.Security.Cryptography;
using System.Text;
using DotNet.Testcontainers.Builders;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;
using ShweEain.Admin.Infrastructure;
using ShweEain.BuildingBlocks.Infrastructure.Messaging;
using ShweEain.Notification.Application;
using ShweEain.Notification.Infrastructure;
using ShweEain.Search.Infrastructure;
using Testcontainers.RabbitMq;

namespace ShweEain.Core.IntegrationTests;

/// <summary>
/// infrastructure/rabbitmq/setup-users.sh against the compose broker image (K-18, THREAT_MODEL T-11): each service user
/// can declare its real topology, publish its own events and consume its own queues, and is refused everything else.
/// </summary>
public sealed class BrokerPermissionsTests : IAsyncLifetime
{
    private const string VirtualHost = "shweeain";

    private static readonly string[] CoreRetryQueues =
    [
        NotificationTopology.RetryQueue(new NotificationOptions().Queue, new NotificationOptions().RetryDelaySeconds),
        AdminTopology.RetryQueue(new AdminEventOptions().Queue, new AdminEventOptions().RetryDelaySeconds),
    ];

    private readonly string _corePassword = "core-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
    private readonly string _indexerPassword = "indexer-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
    private readonly string _adminPassword = "admin-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
    private RabbitMqContainer _broker = null!;

    public async Task InitializeAsync()
    {
        var script = Path.Combine(RepositoryRoot(), "infrastructure", "rabbitmq", "setup-users.sh");
        _broker = new RabbitMqBuilder(RabbitMqFixture.Image)
            .WithUsername("admin")
            .WithPassword(_adminPassword)
            .WithEnvironment("RABBITMQ_DEFAULT_VHOST", VirtualHost)
            .WithEnvironment("RABBITMQ_CORE_PASSWORD", _corePassword)
            .WithEnvironment("RABBITMQ_SEARCH_INDEXER_PASSWORD", _indexerPassword)
            .WithPortBinding(15672, true)
            .WithResourceMapping(File.ReadAllBytes(script), FilePath.Of("/opt/shweeain/setup-users.sh"))
            .Build();
        await _broker.StartAsync();
        await RunSetupAsync();
    }

    public async Task DisposeAsync() => await _broker.DisposeAsync();

    [Fact]
    public async Task Running_the_setup_again_keeps_the_users_working()
    {
        await RunSetupAsync();
        await using var core = await ConnectAsync("shweeain_core", _corePassword);
        Assert.True(core.IsOpen);
    }

    [Fact]
    public async Task Setup_removes_every_old_retry_queue_waits_for_messages_and_keeps_current_ones()
    {
        // A broker from before Phase 21: every retry queue dead-letters into the default exchange.
        var notification = new NotificationOptions().Queue;
        var reports = new AdminEventOptions().Queue;
        var indexer = new SearchIndexerOptions();
        var old = IndexerTopology.Queues(indexer.Queue)
            .SelectMany(q => indexer.RetryDelays.Select(delay => (Retry: IndexerTopology.RetryQueue(q.Queue, delay), Main: q.Queue)))
            .Append((Retry: notification + ".retry", Main: notification))
            .Append((Retry: reports + ".retry", Main: reports))
            .ToList();
        await using var admin = await ConnectAsync("admin", _adminPassword);
        await using var channel = await admin.CreateChannelAsync();
        await channel.QueueDeclareAsync(reports, durable: true, exclusive: false, autoDelete: false);
        foreach (var (retry, main) in old)
        {
            await channel.QueueDeclareAsync(retry, durable: true, exclusive: false, autoDelete: false,
                new Dictionary<string, object?> { ["x-message-ttl"] = 5_000, ["x-dead-letter-exchange"] = string.Empty, ["x-dead-letter-routing-key"] = main });
        }

        // One still waits for its delay: it must come back to the main queue, not be lost with the old retry queue.
        await PublishAsync(admin, string.Empty, reports + ".retry");

        await RunSetupAsync();

        await using (var core = await ConnectAsync("shweeain_core", _corePassword))
        await using (var declare = await core.CreateChannelAsync())
        {
            await NotificationTopology.DeclareAsync(declare, new NotificationOptions(), CancellationToken.None);
            await AdminTopology.DeclareAsync(declare, new AdminEventOptions(), CancellationToken.None);
            Assert.Equal(1u, (await channel.QueueDeclarePassiveAsync(reports)).MessageCount);
            await PublishAsync(core, NotificationTopology.RequeueExchange(notification), CoreRetryQueues[0]);
        }

        await using (var search = await ConnectAsync("shweeain_search_indexer", _indexerPassword))
        await using (var declare = await search.CreateChannelAsync())
        {
            await IndexerTopology.DeclareAsync(declare, indexer, CancellationToken.None);
        }

        // Current retry queues survive the next broker start, empty or not.
        await RunSetupAsync();
        foreach (var retry in old.Select(q => q.Retry).Where(q => q.StartsWith(indexer.Queue, StringComparison.Ordinal)).Concat(CoreRetryQueues))
        {
            await channel.QueueDeclarePassiveAsync(retry);
        }
    }

    [Fact]
    public async Task A_changed_retry_delay_does_not_stop_the_consumers()
    {
        await using var core = await ConnectAsync("shweeain_core", _corePassword);
        await using var channel = await core.CreateChannelAsync();
        foreach (var seconds in new[] { 10, 20 })
        {
            await NotificationTopology.DeclareAsync(channel, new NotificationOptions { RetryDelaySeconds = seconds }, CancellationToken.None);
            await AdminTopology.DeclareAsync(channel, new AdminEventOptions { RetryDelaySeconds = seconds }, CancellationToken.None);
        }

        Assert.True(channel.IsOpen);
    }

    [Fact]
    public async Task Core_declares_its_topology_publishes_its_events_and_retries_through_its_requeue_exchange()
    {
        await using var connection = await ConnectAsync("shweeain_core", _corePassword);
        await using (var channel = await connection.CreateChannelAsync())
        {
            await NotificationTopology.DeclareAsync(channel, new NotificationOptions(), CancellationToken.None);
            await AdminTopology.DeclareAsync(channel, new AdminEventOptions(), CancellationToken.None);
            foreach (var exchange in new[] { EventExchanges.Listing, EventExchanges.Location, EventExchanges.Profile, EventExchanges.Wanted, EventExchanges.Messaging })
            {
                await channel.ExchangeDeclareAsync(exchange, ExchangeType.Topic, durable: true, autoDelete: false);
            }
        }

        foreach (var exchange in new[] { EventExchanges.Listing, EventExchanges.Location, EventExchanges.Profile, EventExchanges.Wanted, EventExchanges.Messaging })
        {
            await PublishAsync(connection, exchange, "test.event");
        }

        await PublishAsync(connection, NotificationTopology.RequeueExchange(new NotificationOptions().Queue), CoreRetryQueues[0]);
        await using var consume = await connection.CreateChannelAsync();
        Assert.NotNull(await consume.BasicGetAsync(CoreRetryQueues[0], autoAck: true));
    }

    [Fact]
    public async Task Indexer_declares_its_topology_publishes_alerts_and_replays_through_its_requeue_exchange()
    {
        await using var connection = await ConnectAsync("shweeain_search_indexer", _indexerPassword);
        var options = new SearchIndexerOptions();
        await using (var channel = await connection.CreateChannelAsync())
        {
            await IndexerTopology.DeclareAsync(channel, options, CancellationToken.None);
            await channel.ExchangeDeclareAsync(EventExchanges.Alert, ExchangeType.Topic, durable: true, autoDelete: false);
        }

        await PublishAsync(connection, EventExchanges.Alert, "alert.matched");
        await PublishAsync(connection, IndexerTopology.RequeueExchange(options.Queue), IndexerTopology.DeadLetterQueue(options.Queue));
        await using var consume = await connection.CreateChannelAsync();
        Assert.NotNull(await consume.BasicGetAsync(IndexerTopology.DeadLetterQueue(options.Queue), autoAck: true));
    }

    [Fact]
    public async Task Core_cannot_publish_alerts_or_touch_the_indexer_queues()
    {
        await using var indexer = await ConnectAsync("shweeain_search_indexer", _indexerPassword);
        await using (var setup = await indexer.CreateChannelAsync())
        {
            await IndexerTopology.DeclareAsync(setup, new SearchIndexerOptions(), CancellationToken.None);
            await setup.ExchangeDeclareAsync(EventExchanges.Alert, ExchangeType.Topic, durable: true, autoDelete: false);
        }

        await using var core = await ConnectAsync("shweeain_core", _corePassword);
        await AssertRefusedAsync(() => PublishAsync(core, EventExchanges.Alert, "alert.matched"));
        await AssertRefusedAsync(async () =>
        {
            await using var channel = await core.CreateChannelAsync();
            await channel.BasicGetAsync("search.indexer", autoAck: true);
        });
        await AssertRefusedAsync(() => PublishAsync(core, string.Empty, "search.indexer"));
        await AssertRefusedAsync(() => PublishAsync(core, IndexerTopology.RequeueExchange("search.indexer"), "search.indexer"));
        await AssertRefusedAsync(async () =>
        {
            await using var channel = await core.CreateChannelAsync();
            await channel.QueueDeclareAsync("core.snoop", durable: false, exclusive: false, autoDelete: true);
        });
    }

    [Fact]
    public async Task Indexer_cannot_publish_listing_or_messaging_events_or_read_core_queues()
    {
        await using var core = await ConnectAsync("shweeain_core", _corePassword);
        await using (var setup = await core.CreateChannelAsync())
        {
            await NotificationTopology.DeclareAsync(setup, new NotificationOptions(), CancellationToken.None);
            await setup.ExchangeDeclareAsync(EventExchanges.Listing, ExchangeType.Topic, durable: true, autoDelete: false);
            await setup.ExchangeDeclareAsync(EventExchanges.Messaging, ExchangeType.Topic, durable: true, autoDelete: false);
        }

        await using var indexer = await ConnectAsync("shweeain_search_indexer", _indexerPassword);
        await AssertRefusedAsync(() => PublishAsync(indexer, EventExchanges.Listing, "listing.published"));
        await AssertRefusedAsync(() => PublishAsync(indexer, EventExchanges.Messaging, "messaging.message_received"));
        await AssertRefusedAsync(async () =>
        {
            await using var channel = await indexer.CreateChannelAsync();
            await channel.BasicGetAsync(new NotificationOptions().Queue, autoAck: true);
        });
        await AssertRefusedAsync(async () =>
        {
            // Binding its own queue to messaging events would let it read chat notifications.
            await using var channel = await indexer.CreateChannelAsync();
            await channel.QueueBindAsync("search.indexer", EventExchanges.Messaging, "#");
        });
        await AssertRefusedAsync(() => PublishAsync(indexer, string.Empty, new NotificationOptions().Queue));
        await AssertRefusedAsync(() => PublishAsync(indexer, string.Empty, new AdminEventOptions().Queue));
    }

    [Fact]
    public async Task Service_users_cannot_use_the_management_api_or_another_virtual_host()
    {
        using var http = new HttpClient { BaseAddress = new Uri($"http://{_broker.Hostname}:{_broker.GetMappedPublicPort(15672)}") };
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/overview");
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue(
            "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes("shweeain_core:" + _corePassword)));
        using var response = await http.SendAsync(request);
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, response.StatusCode);

        await Assert.ThrowsAnyAsync<Exception>(() => ConnectAsync("shweeain_core", _corePassword, "/"));
    }

    private async Task RunSetupAsync()
    {
        var result = await _broker.ExecAsync(["/bin/sh", "/opt/shweeain/setup-users.sh"]);
        Assert.True(result.ExitCode == 0, result.Stderr + result.Stdout);
    }

    private async Task<IConnection> ConnectAsync(string user, string password, string virtualHost = VirtualHost) =>
        await new ConnectionFactory
        {
            HostName = _broker.Hostname,
            Port = _broker.GetMappedPublicPort(RabbitMqBuilder.RabbitMqPort),
            VirtualHost = virtualHost,
            UserName = user,
            Password = password,
        }.CreateConnectionAsync();

    /// <summary>Publishes with confirmations, so a refused publish surfaces here instead of closing the channel later.</summary>
    private static async Task PublishAsync(IConnection connection, string exchange, string routingKey)
    {
        await using var channel = await connection.CreateChannelAsync(new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true));
        await channel.BasicPublishAsync(exchange, routingKey, mandatory: false, new BasicProperties(), "{}"u8.ToArray());
    }

    private static async Task AssertRefusedAsync(Func<Task> action)
    {
        var error = await Assert.ThrowsAnyAsync<Exception>(action);
        var shutdown = (error as OperationInterruptedException)?.ShutdownReason
            ?? (error as AlreadyClosedException)?.ShutdownReason
            ?? (error.InnerException as OperationInterruptedException)?.ShutdownReason;
        Assert.True(shutdown?.ReplyCode == 403, $"Expected ACCESS_REFUSED (403), got {error.GetType().Name}: {error.Message}");
    }

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "CLAUDE.md")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Repository root not found.");
    }
}
