using System.ComponentModel.DataAnnotations;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using ShweEain.BuildingBlocks.Infrastructure.Messaging;
using ShweEain.Listing.Infrastructure.Persistence;

namespace ShweEain.Listing.Infrastructure;

public sealed class ListingOutboxOptions
{
    public const string SectionName = "ListingOutbox";

    public bool Enabled { get; set; } = true;

    [Range(50, 60_000)] public int PollIntervalMilliseconds { get; set; } = 500;

    [Range(1, 1000)] public int BatchSize { get; set; } = 100;

    /// <summary>Longest wait between attempts while publishing keeps failing (exponential backoff from the poll interval).</summary>
    [Range(1, 600)] public int MaxBackoffSeconds { get; set; } = 30;

    /// <summary>Time allowed for publishing one batch and receiving the broker's confirmations.</summary>
    [Range(1, 300)] public int PublishTimeoutSeconds { get; set; } = 15;
}

/// <summary>
/// Publishes <c>listing.outbox</c> rows to the <c>listing.events</c> exchange (ADR-0005). Rows are claimed with
/// <c>FOR UPDATE SKIP LOCKED</c>, so several Core.Api instances can run the relay; each message waits for the broker's
/// confirmation and is published as mandatory, so an unroutable message (no queue bound yet) stays in the outbox and
/// is retried. Delivery is at least once: consumers deduplicate by aggregate version (DOMAIN_EVENTS.md §5).
/// </summary>
internal sealed partial class ListingOutboxRelay(
    IServiceScopeFactory scopes,
    IRabbitMqConnection rabbit,
    IOptions<ListingOutboxOptions> options,
    TimeProvider clock,
    ILogger<ListingOutboxRelay> logger) : BackgroundService
{
    private IChannel? _channel;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (!settings.Enabled)
        {
            return;
        }

        var poll = TimeSpan.FromMilliseconds(settings.PollIntervalMilliseconds);
        var delay = poll;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                while (await PublishBatchAsync(stoppingToken).ConfigureAwait(false) == settings.BatchSize)
                {
                }

                delay = poll;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
#pragma warning disable CA1031 // The relay must survive broker and database outages; it backs off and retries.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                // Head-of-line: the oldest unpublished row is retried first, so one unroutable message holds back later
                // ones until it goes out (KNOWN_ISSUES K-37). Nothing is lost.
                delay = TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, TimeSpan.FromSeconds(settings.MaxBackoffSeconds).Ticks));
                LogPublishFailed(logger, ex, delay.TotalSeconds);
                await ResetChannelAsync().ConfigureAwait(false);
            }

            try
            {
                await Task.Delay(delay, clock, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    /// <summary>Publishes up to one batch; returns the number of messages published.</summary>
    internal async Task<int> PublishBatchAsync(CancellationToken cancellationToken)
    {
        // Connect before locking rows, and bound the time rows stay locked while waiting for confirmations.
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(options.Value.PublishTimeoutSeconds));
        var channel = await ChannelAsync(timeout.Token).ConfigureAwait(false);
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ListingDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var batch = options.Value.BatchSize;
        var pending = await db.Database.SqlQuery<PendingMessage>($"""
            SELECT id AS "Id", event_type AS "EventType", occurred_at AS "OccurredAt", payload::text AS "Payload"
            FROM listing.outbox
            WHERE published_at IS NULL
            ORDER BY occurred_at, id
            LIMIT {batch}
            FOR UPDATE SKIP LOCKED
            """).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (pending.Count == 0)
        {
            return 0;
        }

        foreach (var message in pending)
        {
            try
            {
                var properties = new BasicProperties
                {
                    MessageId = message.Id.ToString(),
                    Type = message.EventType,
                    ContentType = "application/json",
                    DeliveryMode = DeliveryModes.Persistent,
                    Timestamp = new AmqpTimestamp(message.OccurredAt.ToUnixTimeSeconds()),
                };
                await channel.BasicPublishAsync(EventExchanges.Listing, message.EventType, mandatory: true, properties, Encoding.UTF8.GetBytes(message.Payload), timeout.Token).ConfigureAwait(false);
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                // Includes the publish timeout. Rows published before the failure go out again later (at least once).
                await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                await db.Database.ExecuteSqlAsync($"UPDATE listing.outbox SET attempts = attempts + 1 WHERE id = {message.Id}", CancellationToken.None).ConfigureAwait(false);
                throw;
            }
        }

        var ids = pending.Select(m => m.Id).ToArray();
        var now = clock.GetUtcNow();
        await db.Database.ExecuteSqlAsync($"UPDATE listing.outbox SET published_at = {now}, attempts = attempts + 1 WHERE id = ANY({ids})", cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return pending.Count;
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken).ConfigureAwait(false);
        await ResetChannelAsync().ConfigureAwait(false);
    }

    private async Task<IChannel> ChannelAsync(CancellationToken cancellationToken)
    {
        if (_channel is { IsOpen: true })
        {
            return _channel;
        }

        await ResetChannelAsync().ConfigureAwait(false);
        var connection = await rabbit.GetAsync(cancellationToken).ConfigureAwait(false);
        var channel = await connection.CreateChannelAsync(new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true), cancellationToken).ConfigureAwait(false);
        await channel.ExchangeDeclareAsync(EventExchanges.Listing, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: cancellationToken).ConfigureAwait(false);
        _channel = channel;
        return channel;
    }

    private async Task ResetChannelAsync()
    {
        if (_channel is not null)
        {
            await _channel.DisposeAsync().ConfigureAwait(false);
            _channel = null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Publishing listing outbox messages failed; retrying in {DelaySeconds} s.")]
    private static partial void LogPublishFailed(ILogger logger, Exception exception, double delaySeconds);

    internal sealed record PendingMessage(Guid Id, string EventType, DateTimeOffset OccurredAt, string Payload);
}
