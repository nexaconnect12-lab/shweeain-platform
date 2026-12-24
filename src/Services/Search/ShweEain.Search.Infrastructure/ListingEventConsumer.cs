using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using ShweEain.BuildingBlocks.Infrastructure.Messaging;
using ShweEain.Search.Application;
using ShweEain.Search.Infrastructure.Persistence;

namespace ShweEain.Search.Infrastructure;

public sealed class SearchIndexerOptions
{
    public const string SectionName = "SearchIndexer";

    public bool Enabled { get; set; } = true;

    /// <summary>Queue for state-carrying events; visibility events use <c>&lt;Queue&gt;.visibility</c> (DOMAIN_EVENTS.md §3).</summary>
    [Required, RegularExpression("^[a-z][a-z0-9_.-]{2,100}$")] public string Queue { get; set; } = "search.indexer";

    [Range(1, 500)] public ushort PrefetchCount { get; set; } = 16;

    /// <summary>Delay before each retry; after the last one the message goes to <c>&lt;queue&gt;.dlq</c>. Default 1 s, 5 s, 30 s, 2 min, 10 min.</summary>
    public int[]? RetryDelaysMilliseconds { get; set; }

    [Range(1, 300)] public int ConnectRetrySeconds { get; set; } = 5;

    /// <summary>Listing ↔ station distances are stored up to this straight-line distance (MRT_SEARCH_DESIGN.md §2).</summary>
    [Range(250, 5000)] public int StationDistanceMeters { get; set; } = 2000;

    /// <summary>
    /// Size of the public point grid (K-33/K-42): listings are indexed at the centre of their cell, never at the building
    /// point (<see cref="PublicPointGrid"/>). Search.Api's <c>Search:Location:MinPointRadiusMeters</c> must be at least this
    /// (readiness check <c>search-public-point-grid</c>). A change re-snaps the stored points at the next start; run
    /// <c>rebuild-search-index</c> afterwards for cells computed from the exact points again.
    /// </summary>
    [Range(PublicPointGrid.MinCellMeters, PublicPointGrid.MaxCellMeters)] public int PublicPointCellMeters { get; set; } = 150;

    /// <summary>How often the dead-letter queues are counted (gauge <c>shweeain.search.indexer.dlq</c>, error log on growth).</summary>
    [Range(5, 3600)] public int DeadLetterCheckSeconds { get; set; } = 60;

    /// <summary>Time allowed for recomputing all station distances after <see cref="StationDistanceMeters"/> changed (K-41).</summary>
    [Range(10, 7200)] public int RecomputeTimeoutSeconds { get; set; } = 900;

    /// <summary>Larger messages go to the DLQ without being parsed (snapshots and location events are a few KiB).</summary>
    [Range(4096, 4 * 1024 * 1024)] public int MaxMessageBytes { get; set; } = 256 * 1024;

    internal IReadOnlyList<int> RetryDelays => RetryDelaysMilliseconds is { Length: > 0 } configured ? configured : [1_000, 5_000, 30_000, 120_000, 600_000];
}

/// <summary>Queues, bindings, retry queues and dead-letter queues of the indexer (DOMAIN_EVENTS.md §3, ADR-0005).</summary>
internal static class IndexerTopology
{
    public const string RetryHeader = "x-shweeain-retry";
    public const string ErrorHeader = "x-shweeain-error";

    public static string VisibilityQueue(string queue) => queue + ".visibility";

    /// <summary>Location master data (areas, lines, stations, postal points) from <c>location.events</c>.</summary>
    public static string LocationQueue(string queue) => queue + ".location";

    /// <summary>Block lists and account deletions from <c>profile.events</c> (K-40).</summary>
    public static string ProfileQueue(string queue) => queue + ".profile";

    /// <summary>Room Wanted requests from <c>wanted.events</c> (ADR-0016).</summary>
    public static string WantedQueue(string queue) => queue + ".wanted";

    /// <summary>
    /// Direct exchange for retries and dead-lettering by queue name. Not the default exchange: write on that one would let
    /// a service publish into any queue on the virtual host, including another service's (K-18).
    /// </summary>
    public static string RequeueExchange(string queue) => queue + ".requeue";

    public static string DeadLetterQueue(string queue) => queue + ".dlq";

    /// <summary>The delay is part of the name, so changing the configured delays never conflicts with existing queues.</summary>
    public static string RetryQueue(string queue, int delayMilliseconds) => string.Create(CultureInfo.InvariantCulture, $"{queue}.retry.{delayMilliseconds}ms");

    public static IEnumerable<(string Queue, string Exchange, IReadOnlySet<string> Events)> Queues(string queue) =>
    [
        (queue, EventExchanges.Listing, ListingEventProcessor.SnapshotEvents),
        (VisibilityQueue(queue), EventExchanges.Listing, ListingEventProcessor.VisibilityEvents),
        (LocationQueue(queue), EventExchanges.Location, LocationEventProcessor.Events),
        (ProfileQueue(queue), EventExchanges.Profile, ProfileEventProcessor.Events),
        (WantedQueue(queue), EventExchanges.Wanted, WantedEventProcessor.Events),
    ];

    public static async Task DeclareAsync(IChannel channel, SearchIndexerOptions options, CancellationToken cancellationToken)
    {
        foreach (var exchange in new[] { EventExchanges.Listing, EventExchanges.Location, EventExchanges.Profile, EventExchanges.Wanted })
        {
            await channel.ExchangeDeclareAsync(exchange, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: cancellationToken).ConfigureAwait(false);
        }

        // Before the queues: retry queues dead-letter into it, and the broker checks that exchange when one is declared.
        var requeue = RequeueExchange(options.Queue);
        await channel.ExchangeDeclareAsync(requeue, ExchangeType.Direct, durable: true, autoDelete: false, cancellationToken: cancellationToken).ConfigureAwait(false);
        foreach (var (queue, exchange, events) in Queues(options.Queue))
        {
            await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken).ConfigureAwait(false);
            await channel.QueueBindAsync(queue, requeue, queue, cancellationToken: cancellationToken).ConfigureAwait(false);
            foreach (var routingKey in events)
            {
                await channel.QueueBindAsync(queue, exchange, routingKey, cancellationToken: cancellationToken).ConfigureAwait(false);
            }

            await channel.QueueDeclareAsync(DeadLetterQueue(queue), durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken).ConfigureAwait(false);
            await channel.QueueBindAsync(DeadLetterQueue(queue), requeue, DeadLetterQueue(queue), cancellationToken: cancellationToken).ConfigureAwait(false);
            foreach (var delay in options.RetryDelays.Distinct())
            {
                var arguments = new Dictionary<string, object?>
                {
                    ["x-message-ttl"] = delay,
                    ["x-dead-letter-exchange"] = requeue,
                    ["x-dead-letter-routing-key"] = queue,
                };
                await channel.QueueDeclareAsync(RetryQueue(queue, delay), durable: true, exclusive: false, autoDelete: false, arguments, cancellationToken: cancellationToken).ConfigureAwait(false);
                await channel.QueueBindAsync(RetryQueue(queue, delay), requeue, RetryQueue(queue, delay), cancellationToken: cancellationToken).ConfigureAwait(false);
            }
        }
    }
}

/// <summary>Whether the consumer is running; read by the readiness check.</summary>
internal sealed class IndexerStatus
{
    private volatile bool _consuming;

    public bool Consuming
    {
        get => _consuming;
        set => _consuming = value;
    }
}

internal sealed class IndexerHealthCheck(IndexerStatus status, IOptions<SearchIndexerOptions> options) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        Task.FromResult(!options.Value.Enabled || status.Consuming
            ? HealthCheckResult.Healthy()
            : new HealthCheckResult(context.Registration.FailureStatus, "The listing event consumer is not running."));
}

/// <summary>Sorts processing failures: permanent (dead-letter now), infrastructure (requeue, keep the budget), other (retry).</summary>
internal static class FailureKind
{
    public static bool IsPermanent(Exception ex) => Chain(ex).Any(e =>
        e is OverflowException || (e is PostgresException p && (p.SqlState.StartsWith("22", StringComparison.Ordinal) || p.SqlState.StartsWith("23", StringComparison.Ordinal))));

    public static bool IsInfrastructure(Exception ex) => Chain(ex).Any(e =>
        e is TimeoutException or System.Net.Sockets.SocketException || (e is NpgsqlException n && n.IsTransient));

    public static string Describe(Exception ex) =>
        Chain(ex).OfType<PostgresException>().FirstOrDefault() is { } p ? "postgres:" + p.SqlState : ex.GetType().Name;

    private static IEnumerable<Exception> Chain(Exception ex)
    {
        for (var e = (Exception?)ex; e is not null; e = e.InnerException)
        {
            yield return e;
        }
    }
}

/// <summary>
/// Consumes listing events into the read model. Processing is idempotent (version check in the writer), so redelivery
/// is harmless. A failing message is retried through delay queues and then dead-lettered; a malformed one is
/// dead-lettered at once. Each message is acknowledged only after it was applied, retried or dead-lettered.
/// </summary>
internal sealed partial class ListingEventConsumer(
    IRabbitMqConnection rabbit,
    IndexerStatus status,
    IServiceScopeFactory scopes,
    IOptions<SearchIndexerOptions> options,
    IndexerMetrics metrics,
    TimeProvider clock,
    ILogger<ListingEventConsumer> logger) : BackgroundService
{
    private IChannel? _consumeChannel;
    private IChannel? _publishChannel;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (!settings.Enabled)
        {
            return;
        }

        // Consume until the broker closes our channel or cancels the consumer (not something automatic recovery
        // restores), then start again. Readiness reports whether the consumer is running. The station distances are
        // brought to the configured radius alongside (K-41).
        var radius = EnsureRadiusAsync(settings, stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var stopped = await StartConsumingAsync(settings, stoppingToken).ConfigureAwait(false);
                status.Consuming = true;
                await stopped.WaitAsync(stoppingToken).ConfigureAwait(false);
                LogConsumerStopped(logger);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
#pragma warning disable CA1031 // Keep trying until the broker is reachable.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogConnectFailed(logger, ex);
            }

            status.Consuming = false;
            await CloseChannelsAsync().ConfigureAwait(false);
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(settings.ConnectRetrySeconds), stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        status.Consuming = false;
        await radius.ConfigureAwait(false);
    }

    private async Task EnsureRadiusAsync(SearchIndexerOptions settings, CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<SearchDbContext>();
                var timeout = TimeSpan.FromSeconds(settings.RecomputeTimeoutSeconds);

                // The public point grid first: re-snapping rewrites the distances of the listings it moves and must not
                // run alongside the radius adjustment (both work under the shared derived-location lock).
                if (await PublicPointGridSetting.EnsureAsync(db, settings.PublicPointCellMeters, settings.StationDistanceMeters, timeout, stoppingToken).ConfigureAwait(false) is { } moved)
                {
                    LogGridApplied(logger, settings.PublicPointCellMeters, moved);
                }

                if (await StationDistanceRadius.EnsureAsync(db, settings.StationDistanceMeters, timeout, stoppingToken).ConfigureAwait(false))
                {
                    LogRadiusRecomputed(logger, settings.StationDistanceMeters);
                }

                return;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // Retried; consuming continues meanwhile.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogRadiusFailed(logger, ex);
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(settings.ConnectRetrySeconds), stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken).ConfigureAwait(false);
        await CloseChannelsAsync().ConfigureAwait(false);
    }

    /// <summary>Starts both consumers; the returned task completes when the broker stops them.</summary>
    private async Task<Task> StartConsumingAsync(SearchIndexerOptions settings, CancellationToken cancellationToken)
    {
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var connection = await rabbit.GetAsync(cancellationToken).ConfigureAwait(false);
        _publishChannel = await connection.CreateChannelAsync(new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true), cancellationToken).ConfigureAwait(false);
        _consumeChannel = await connection.CreateChannelAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        _consumeChannel.ChannelShutdownAsync += (_, args) =>
        {
            if (args.Initiator != ShutdownInitiator.Application)
            {
                stopped.TrySetResult();
            }

            return Task.CompletedTask;
        };
        await _consumeChannel.BasicQosAsync(0, settings.PrefetchCount, global: false, cancellationToken).ConfigureAwait(false);
        await IndexerTopology.DeclareAsync(_consumeChannel, settings, cancellationToken).ConfigureAwait(false);
        foreach (var (queue, _, _) in IndexerTopology.Queues(settings.Queue))
        {
            var consumer = new AsyncEventingBasicConsumer(_consumeChannel);
            consumer.ReceivedAsync += (_, delivery) => HandleAsync(queue, delivery, settings, cancellationToken);
            consumer.UnregisteredAsync += (_, _) =>
            {
                stopped.TrySetResult();
                return Task.CompletedTask;
            };
            await _consumeChannel.BasicConsumeAsync(queue, autoAck: false, consumer, cancellationToken).ConfigureAwait(false);
        }

        LogConsuming(logger, settings.Queue);
        return stopped.Task;
    }

    private async Task HandleAsync(string queue, BasicDeliverEventArgs delivery, SearchIndexerOptions settings, CancellationToken cancellationToken)
    {
        var channel = _consumeChannel!;
        var messageId = delivery.BasicProperties.MessageId;
        string? target = null;
        int? retry = null;
        string? error = null;
        try
        {
            if (delivery.Body.Length > settings.MaxMessageBytes)
            {
                throw new InvalidListingEventException($"Message larger than {settings.MaxMessageBytes} bytes.");
            }

            await using var scope = scopes.CreateAsyncScope();
            var outcome = queue == IndexerTopology.LocationQueue(settings.Queue)
                ? await scope.ServiceProvider.GetRequiredService<LocationEventProcessor>().HandleAsync(delivery.Body, cancellationToken).ConfigureAwait(false)
                : queue == IndexerTopology.ProfileQueue(settings.Queue)
                    ? await scope.ServiceProvider.GetRequiredService<ProfileEventProcessor>().HandleAsync(delivery.Body, cancellationToken).ConfigureAwait(false)
                    : queue == IndexerTopology.WantedQueue(settings.Queue)
                        ? await scope.ServiceProvider.GetRequiredService<WantedEventProcessor>().HandleAsync(delivery.Body, cancellationToken).ConfigureAwait(false)
                        : await scope.ServiceProvider.GetRequiredService<ListingEventProcessor>().HandleAsync(delivery.Body, cancellationToken).ConfigureAwait(false);
            LogProcessed(logger, delivery.BasicProperties.Type, messageId, outcome);
            metrics.Processed(queue, outcome.ToString());
            if (outcome == IndexOutcome.Applied)
            {
                metrics.Applied(queue, delivery.BasicProperties, clock.GetUtcNow());
            }
        }
        catch (Exception ex) when (ex is InvalidListingEventException or InvalidLocationEventException or InvalidProfileEventException or InvalidWantedEventException)
        {
            LogInvalid(logger, ex, messageId);
            metrics.Processed(queue, "Invalid");
            (target, error) = (IndexerTopology.DeadLetterQueue(queue), "invalid: " + ex.Message);
        }
        catch (Exception ex) when (FailureKind.IsPermanent(ex))
        {
            // Data the database will never accept (constraint, value out of range): retrying cannot help.
            LogInvalid(logger, ex, messageId);
            (target, error) = (IndexerTopology.DeadLetterQueue(queue), FailureKind.Describe(ex));
        }
        catch (Exception ex) when (FailureKind.IsInfrastructure(ex) && !cancellationToken.IsCancellationRequested)
        {
            // Database or network outage: do not spend the retry budget. Pause, then put the message back.
            LogInfrastructureFailure(logger, ex, messageId);
            await Task.Delay(TimeSpan.FromSeconds(settings.ConnectRetrySeconds), cancellationToken).ConfigureAwait(false);
            await SettleAsync(async () => await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: true, cancellationToken).ConfigureAwait(false), messageId).ConfigureAwait(false);
            return;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            var delays = settings.RetryDelays;
            var attempt = RetryCount(delivery.BasicProperties, delays.Count);
            target = attempt < delays.Count ? IndexerTopology.RetryQueue(queue, delays[attempt]) : IndexerTopology.DeadLetterQueue(queue);
            (retry, error) = (attempt + 1, FailureKind.Describe(ex));
            LogFailed(logger, ex, messageId, attempt + 1, target);
        }

        await SettleAsync(async () =>
        {
            if (target is not null)
            {
                await ForwardAsync(target, delivery, retry, error!, cancellationToken).ConfigureAwait(false);
            }

            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken).ConfigureAwait(false);
        }, messageId).ConfigureAwait(false);

        // If forwarding or acknowledging failed, put the message back rather than holding a prefetch slot forever.
        async Task SettleAsync(Func<Task> settle, string? id)
        {
            try
            {
                await settle().ConfigureAwait(false);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                LogSettleFailed(logger, ex, id);
                try
                {
                    await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: true, cancellationToken).ConfigureAwait(false);
                }
#pragma warning disable CA1031 // The channel is gone; the broker redelivers unacknowledged messages.
                catch (Exception)
#pragma warning restore CA1031
                {
                }
            }
        }
    }

    private async Task ForwardAsync(string queue, BasicDeliverEventArgs delivery, int? retry, string error, CancellationToken cancellationToken)
    {
        var properties = new BasicProperties(delivery.BasicProperties)
        {
            Headers = new Dictionary<string, object?>(delivery.BasicProperties.Headers ?? new Dictionary<string, object?>()),
            DeliveryMode = DeliveryModes.Persistent,
        };
        if (retry is { } count)
        {
            properties.Headers[IndexerTopology.RetryHeader] = count;
        }

        properties.Headers[IndexerTopology.ErrorHeader] = error.Length <= 200 ? error : error[..200];
        await _publishChannel!.BasicPublishAsync(IndexerTopology.RequeueExchange(options.Value.Queue), queue, mandatory: true, properties, delivery.Body.ToArray(), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The retry header comes from the broker and is not trusted: only an integer counts, clamped to the budget.</summary>
    internal static int RetryCount(IReadOnlyBasicProperties properties, int budget)
    {
        var value = properties.Headers is { } headers && headers.TryGetValue(IndexerTopology.RetryHeader, out var raw) ? raw : null;
        long count = value switch
        {
            int i => i,
            long l => l,
            short s => s,
            byte b => b,
            _ => 0,
        };
        return (int)Math.Clamp(count, 0, budget);
    }

    private async Task CloseChannelsAsync()
    {
        foreach (var channel in new[] { _consumeChannel, _publishChannel })
        {
            if (channel is not null)
            {
                await channel.DisposeAsync().ConfigureAwait(false);
            }
        }

        _consumeChannel = null;
        _publishChannel = null;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Station distances recomputed for a radius of {Meters} m.")]
    private static partial void LogRadiusRecomputed(ILogger logger, int meters);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Public point grid set to {Meters} m cells: {Moved} indexed listings re-snapped from their stored points. Run rebuild-search-index to compute their cells from the exact points again.")]
    private static partial void LogGridApplied(ILogger logger, int meters, int moved);

    [LoggerMessage(Level = LogLevel.Error, Message = "Station distance radius or public point grid adjustment failed; retrying.")]
    private static partial void LogRadiusFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The broker stopped the search indexer's consumer; restarting.")]
    private static partial void LogConsumerStopped(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Event {MessageId}: database or network unavailable; message requeued after a pause.")]
    private static partial void LogInfrastructureFailure(ILogger logger, Exception exception, string? messageId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Event {MessageId} could not be forwarded or acknowledged; requeued.")]
    private static partial void LogSettleFailed(ILogger logger, Exception exception, string? messageId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Connecting the search indexer to RabbitMQ failed; retrying.")]
    private static partial void LogConnectFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Search indexer consuming from {Queue} and its visibility queue.")]
    private static partial void LogConsuming(ILogger logger, string queue);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Event {EventType} {MessageId}: {Outcome}.")]
    private static partial void LogProcessed(ILogger logger, string? eventType, string? messageId, IndexOutcome outcome);

    [LoggerMessage(Level = LogLevel.Error, Message = "Event {MessageId} is invalid and was dead-lettered.")]
    private static partial void LogInvalid(ILogger logger, Exception exception, string? messageId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Event {MessageId} failed (attempt {Attempt}); forwarded to {Target}.")]
    private static partial void LogFailed(ILogger logger, Exception exception, string? messageId, int attempt, string target);
}
