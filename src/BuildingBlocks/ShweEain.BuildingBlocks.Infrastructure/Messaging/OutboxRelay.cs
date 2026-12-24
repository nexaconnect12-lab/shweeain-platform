using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics.Metrics;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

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

    /// <summary>
    /// A row the broker refused (returned as unroutable or nacked) this many times is parked: skipped so later rows go
    /// out (K-37), reported by the gauge <c>shweeain.outbox.parked</c> and a log error, and released with
    /// <c>Core.Tools outbox-unpark</c>. Broker or network outages never count. 0 = never park.
    /// </summary>
    [Range(0, 1000)] public int MaxAttempts { get; set; } = 20;

    /// <summary>How often the number of parked rows is counted.</summary>
    [Range(5, 3600)] public int ParkedCheckSeconds { get; set; } = 60;

    /// <summary>Published rows are deleted this many days after they went out (payloads carry personal data, K-127).</summary>
    [Range(1, 365)] public int PublishedRetentionDays { get; set; } = 7;

    internal int AttemptLimit => MaxAttempts == 0 ? int.MaxValue : MaxAttempts;
}

/// <summary>AMQP headers the relay adds.</summary>
public static class OutboxRelayHeaders
{
    /// <summary>The event's <c>occurredAt</c> in Unix milliseconds, for consumer lag metrics.</summary>
    public const string OccurredAt = "x-shweeain-occurred-at";
}

/// <summary>Outbox maintenance for operators (Core.Tools).</summary>
public static class OutboxMaintenance
{
    /// <summary>
    /// Resets the attempts of unpublished rows refused at least <paramref name="minAttempts"/> times (parked rows
    /// included), so the relay tries them again. Returns how many.
    /// </summary>
    public static Task<int> UnparkAsync(DbContext db, OutboxDefinition definition, int minAttempts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(definition);
        var sql = "UPDATE " + definition.CheckedTable + " SET attempts = 0 WHERE published_at IS NULL AND attempts >= {0}";
        return db.Database.ExecuteSqlRawAsync(sql, [minAttempts], cancellationToken);
    }

    /// <summary>
    /// Marks rows published at or after <paramref name="since"/> as unpublished, so the relay sends them again: for
    /// events the broker still held when it, or the database, had to be restored (NFR-DR-01, ADR-0021). Consumers ignore
    /// events they know. Rows past <see cref="OutboxRelayOptions.PublishedRetentionDays"/> are gone. Returns how many.
    /// </summary>
    public static Task<int> ReplayAsync(DbContext db, OutboxDefinition definition, DateTimeOffset since, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(definition);
        var sql = "UPDATE " + definition.CheckedTable + " SET published_at = NULL, attempts = 0 WHERE published_at >= {0}";
        return db.Database.ExecuteSqlRawAsync(sql, [since.ToUniversalTime()], cancellationToken);
    }
}

/// <summary>
/// One outbox table and the exchange its rows go to. <paramref name="Table"/> is a fixed, schema-qualified name from
/// code (never input); <paramref name="SectionName"/> is the configuration section and the options name.
/// <paramref name="NeverParkCondition"/> is an optional SQL condition from code for rows that are never parked however
/// often the broker refuses them (listing visibility events: a hidden listing must never stay searchable, T-03).
/// <paramref name="PurgePublished"/> is false where the runtime role may not delete rows (Location, no personal data) or
/// the module deletes them itself.
/// </summary>
public sealed partial record OutboxDefinition(string SectionName, string Table, string Exchange, string? NeverParkCondition = null, bool PurgePublished = true)
{
    internal string ParkableSql => NeverParkCondition is null ? "TRUE" : $"NOT ({NeverParkCondition})";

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

    private static readonly Meter Meter = new("ShweEain.Messaging");
    private static readonly ConcurrentDictionary<string, long> Parked = new(StringComparer.Ordinal);
#pragma warning disable CA1823 // Kept alive by the meter; read through the callback.
    private static readonly ObservableGauge<long> ParkedGauge = Meter.CreateObservableGauge(
        "shweeain.outbox.parked", () => Parked.Select(p => new Measurement<long>(p.Value, new KeyValuePair<string, object?>("table", p.Key))), "{message}", "Outbox rows parked after repeated broker refusals");
#pragma warning restore CA1823

    private readonly string _table = definition.CheckedTable;

    // Built once from the validated, code-defined table name; every value is a parameter.
    private readonly string _selectSql = "SELECT id AS \"Id\", event_type AS \"EventType\", occurred_at AS \"OccurredAt\", payload::text AS \"Payload\" FROM " +
        definition.CheckedTable + " WHERE published_at IS NULL AND (attempts < {1} OR NOT " + definition.ParkableSql + ") ORDER BY occurred_at, id LIMIT {0} FOR UPDATE SKIP LOCKED";

    private readonly string _parkedSql = "SELECT count(*)::int AS \"Value\" FROM " + definition.CheckedTable + " WHERE published_at IS NULL AND attempts >= {0} AND " + definition.ParkableSql;
    private readonly string _purgeSql = "DELETE FROM " + definition.CheckedTable + " WHERE id = ANY (ARRAY(SELECT id FROM " + definition.CheckedTable + " WHERE published_at < {0} LIMIT {1}))";
    private static readonly TimeSpan PurgeInterval = TimeSpan.FromHours(1);
    private const int PurgeBatchSize = 5000;
    private DateTimeOffset _nextPurge = DateTimeOffset.MinValue;
    private DateTimeOffset _nextParkedCheck = DateTimeOffset.MinValue;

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
                await CheckParkedAsync(settings, stoppingToken).ConfigureAwait(false);
                await PurgePublishedAsync(settings, stoppingToken).ConfigureAwait(false);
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
        var pending = await db.Database.SqlQueryRaw<PendingMessage>(_selectSql, settings.BatchSize, settings.AttemptLimit)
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
                    Headers = new Dictionary<string, object?> { [OutboxRelayHeaders.OccurredAt] = message.OccurredAt.ToUnixTimeMilliseconds() },
                };
                await channel.BasicPublishAsync(definition.Exchange, message.EventType, mandatory: true, properties, Encoding.UTF8.GetBytes(message.Payload), publishToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                // Includes the publish timeout. Rows published before the failure go out again later (at least once).
                // Only a refusal of this message (returned or nacked) counts towards parking, never an outage.
                await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                if (ex is PublishException)
                {
                    await db.Database.ExecuteSqlRawAsync(_failedSql, [message.Id], CancellationToken.None).ConfigureAwait(false);
                }

                throw;
            }
        }

        var ids = pending.Select(m => m.Id).ToArray();
        await db.Database.ExecuteSqlRawAsync(_publishedSql, [clock.GetUtcNow(), ids], cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return pending.Count;
    }

    private async Task CheckParkedAsync(OutboxRelayOptions settings, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        if (now < _nextParkedCheck || settings.MaxAttempts == 0)
        {
            return;
        }

        _nextParkedCheck = now.AddSeconds(settings.ParkedCheckSeconds);
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TContext>();
        var parked = await db.Database.SqlQueryRaw<int>(_parkedSql, settings.MaxAttempts).SingleAsync(cancellationToken).ConfigureAwait(false);
        var previous = Parked.GetValueOrDefault(_table);
        Parked[_table] = parked;
        if (parked > 0 && parked != previous)
        {
            LogParked(logger, parked, _table);
        }
    }

    /// <summary>
    /// Deletes published rows past their retention, once an hour. One batch per loop pass, and a failure waits for the next
    /// hour, so neither a backlog nor a failing delete holds up publishing (hide events, T-03).
    /// </summary>
    private async Task PurgePublishedAsync(OutboxRelayOptions settings, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        if (!definition.PurgePublished || now < _nextPurge)
        {
            return;
        }

        _nextPurge = now + PurgeInterval;
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<TContext>();
            var before = now.AddDays(-settings.PublishedRetentionDays);
            if (await db.Database.ExecuteSqlRawAsync(_purgeSql, [before, PurgeBatchSize], cancellationToken).ConfigureAwait(false) == PurgeBatchSize)
            {
                _nextPurge = now; // more to delete: go on after the next publish
            }
        }
#pragma warning disable CA1031 // Cleaning up must never stop publishing.
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            LogPurgeFailed(logger, ex, _table);
        }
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

    [LoggerMessage(Level = LogLevel.Error, Message = "{Count} outbox messages in {Table} are parked after repeated broker refusals; fix the cause, then run Core.Tools outbox-unpark.")]
    private static partial void LogParked(ILogger logger, int count, string table);

    [LoggerMessage(Level = LogLevel.Error, Message = "Old published rows of {Table} could not be deleted; publishing goes on and the deletion is tried again in an hour.")]
    private static partial void LogPurgeFailed(ILogger logger, Exception exception, string table);

    internal sealed record PendingMessage(Guid Id, string EventType, DateTimeOffset OccurredAt, string Payload);
}
