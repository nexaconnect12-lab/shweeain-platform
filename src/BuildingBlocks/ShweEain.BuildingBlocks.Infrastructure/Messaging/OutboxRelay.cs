using System.ComponentModel.DataAnnotations;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace ShweEain.BuildingBlocks.Infrastructure.Messaging;

/// <summary>Settings of one outbox relay (configuration section per outbox, for example <c>ListingOutbox</c>).</summary>
public sealed class OutboxRelayOptions
{
    public bool Enabled { get; set; } = true;

    [Range(50, 60_000)] public int PollIntervalMilliseconds { get; set; } = 500;

    [Range(1, 1000)] public int BatchSize { get; set; } = 100;

    /// <summary>Longest wait between attempts while publishing keeps failing (exponential backoff from the poll interval).</summary>
    [Range(1, 600)] public int MaxBackoffSeconds { get; set; } = 30;

    /// <summary>Time allowed for publishing one batch and receiving the broker's confirmations.</summary>
    [Range(1, 300)] public int PublishTimeoutSeconds { get; set; } = 15;
}

/// <summary>
/// One outbox table and the exchange its rows go to. <paramref name="Table"/> is a fixed, schema-qualified name from
/// code (never input); <paramref name="SectionName"/> is the configuration section and the options name.
/// </summary>
public sealed partial record OutboxDefinition(string SectionName, string Table, string Exchange)
{
    internal string CheckedTable => TableName().IsMatch(Table) ? Table : throw new ArgumentException($"Invalid outbox table '{Table}'.", nameof(Table));

    [GeneratedRegex("^[a-z_]+\\.[a-z_]+$")]
    private static partial Regex TableName();
}

public static class OutboxRelayExtensions
{
    /// <summary>
    /// Runs a relay for <paramref name="definition"/> in this process unless <c>{SectionName}:Enabled</c> is false.
    /// Requires <c>AddRabbitMq()</c> and the module that registers <typeparamref name="TContext"/>.
    /// </summary>
    public static IHostApplicationBuilder AddOutboxRelay<TContext>(this IHostApplicationBuilder builder, OutboxDefinition definition)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(definition);
        _ = definition.CheckedTable;
        builder.Services.AddOptions<OutboxRelayOptions>(definition.SectionName)
            .Bind(builder.Configuration.GetSection(definition.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        builder.Services.AddSingleton<IHostedService>(sp => ActivatorUtilities.CreateInstance<OutboxRelay<TContext>>(sp, definition));
        return builder;
    }
}

/// <summary>
/// Publishes outbox rows to their exchange (ADR-0005). Rows are claimed with <c>FOR UPDATE SKIP LOCKED</c>, so several
/// instances can run the relay; each message waits for the broker's confirmation and is published as mandatory, so an
/// unroutable message (no queue bound yet) stays in the outbox and is retried. Delivery is at least once: consumers
/// deduplicate by aggregate version (DOMAIN_EVENTS.md §5).
/// </summary>
internal sealed partial class OutboxRelay<TContext>(
    OutboxDefinition definition,
    IServiceScopeFactory scopes,
    IRabbitMqConnection rabbit,
    IOptionsMonitor<OutboxRelayOptions> options,
    TimeProvider clock,
    ILogger<OutboxRelay<TContext>> logger) : BackgroundService
    where TContext : DbContext
{
    private readonly string _table = definition.CheckedTable;

    // Built once from the validated, code-defined table name; every value is a parameter.
    private readonly string _selectSql = "SELECT id AS \"Id\", event_type AS \"EventType\", occurred_at AS \"OccurredAt\", payload::text AS \"Payload\" FROM " +
        definition.CheckedTable + " WHERE published_at IS NULL ORDER BY occurred_at, id LIMIT {0} FOR UPDATE SKIP LOCKED";

    private readonly string _failedSql = "UPDATE " + definition.CheckedTable + " SET attempts = attempts + 1 WHERE id = {0}";

    private readonly string _publishedSql = "UPDATE " + definition.CheckedTable + " SET published_at = {0}, attempts = attempts + 1 WHERE id = ANY({1})";
    private IChannel? _channel;

    private OutboxRelayOptions Settings => options.Get(definition.SectionName);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = Settings;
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
                LogPublishFailed(logger, ex, _table, delay.TotalSeconds);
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
        var settings = Settings;
        // Connect before locking rows, and bound the time rows stay locked while waiting for confirmations.
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(settings.PublishTimeoutSeconds));
        var channel = await ChannelAsync(timeout.Token).ConfigureAwait(false);
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TContext>();

        // Contexts configured with a retrying execution strategy need the transaction inside it. A retried batch
        // publishes its messages again, which the at-least-once contract (consumers deduplicate by version) allows.
        return await db.Database.CreateExecutionStrategy()
            .ExecuteAsync(token => PublishBatchAsync(db, channel, settings, timeout.Token, token), cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<int> PublishBatchAsync(TContext db, IChannel channel, OutboxRelayOptions settings, CancellationToken publishToken, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var pending = await db.Database.SqlQueryRaw<PendingMessage>(_selectSql, settings.BatchSize)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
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
                await channel.BasicPublishAsync(definition.Exchange, message.EventType, mandatory: true, properties, Encoding.UTF8.GetBytes(message.Payload), publishToken).ConfigureAwait(false);
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                // Includes the publish timeout. Rows published before the failure go out again later (at least once).
                await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                await db.Database.ExecuteSqlRawAsync(_failedSql, [message.Id], CancellationToken.None).ConfigureAwait(false);
                throw;
            }
        }

        var ids = pending.Select(m => m.Id).ToArray();
        await db.Database.ExecuteSqlRawAsync(_publishedSql, [clock.GetUtcNow(), ids], cancellationToken).ConfigureAwait(false);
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
        await channel.ExchangeDeclareAsync(definition.Exchange, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: cancellationToken).ConfigureAwait(false);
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "Publishing outbox messages from {Table} failed; retrying in {DelaySeconds} s.")]
    private static partial void LogPublishFailed(ILogger logger, Exception exception, string table, double delaySeconds);

    internal sealed record PendingMessage(Guid Id, string EventType, DateTimeOffset OccurredAt, string Payload);
}
