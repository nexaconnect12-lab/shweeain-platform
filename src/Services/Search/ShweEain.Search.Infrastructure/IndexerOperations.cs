using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using RabbitMQ.Client.Exceptions;
using ShweEain.BuildingBlocks.Infrastructure.Messaging;
using ShweEain.Search.Application;

namespace ShweEain.Search.Infrastructure;

/// <summary>
/// Search.Indexer metrics (SEARCH_PERFORMANCE_PLAN §1): <c>shweeain.event.lag</c> (seconds from the event's
/// <c>occurredAt</c> to applied, exported as <c>shweeain_event_lag_seconds</c>), processed messages by outcome, and the
/// dead-letter queue depth.
/// </summary>
internal sealed class IndexerMetrics
{
    private readonly Histogram<double> _lag;
    private readonly Counter<long> _processed;
    private readonly ConcurrentDictionary<string, long> _deadLettered = new(StringComparer.Ordinal);

    public IndexerMetrics(IMeterFactory meters)
    {
        var meter = meters.Create("ShweEain.Search.Indexer");
        _lag = meter.CreateHistogram<double>("shweeain.event.lag", "s", "Event occurredAt to applied in the search index",
            advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = [0.1, 0.25, 0.5, 1, 2, 5, 10, 30, 60, 300] });
        _processed = meter.CreateCounter<long>("shweeain.search.indexer.processed", "{message}", "Indexer messages by queue and outcome");
        meter.CreateObservableGauge("shweeain.search.indexer.dlq", () => _deadLettered.Select(d => new Measurement<long>(d.Value, new KeyValuePair<string, object?>("queue", d.Key))), "{message}", "Messages waiting in dead-letter queues");
    }

    public void Processed(string queue, string outcome) =>
        _processed.Add(1, new KeyValuePair<string, object?>("queue", queue), new KeyValuePair<string, object?>("outcome", outcome));

    /// <summary>
    /// Records the lag from the relay's occurred-at header (milliseconds), falling back to the AMQP timestamp (seconds).
    /// Replays — reconciliation and rebuild events and redriven messages — carry <c>replay=true</c>, so the index-sync
    /// objective (p95 &lt; 5 s) can leave them out. The header comes from the broker and only labels a metric.
    /// </summary>
    public void Applied(string queue, IReadOnlyBasicProperties properties, DateTimeOffset now)
    {
        var replay = properties.Type is { } type && type.EndsWith("_republished", StringComparison.Ordinal)
            || (properties.Headers?.ContainsKey(SearchIndexerCommands.RedrivenHeader) ?? false);
        long? milliseconds = properties.Headers is { } headers && headers.TryGetValue(OutboxRelayHeaders.OccurredAt, out var raw)
            ? raw switch { long l => l, int i => i, _ => null }
            : null;
        milliseconds ??= properties.IsTimestampPresent() ? properties.Timestamp.UnixTime * 1000 : null;
        if (milliseconds is { } ms)
        {
            var lag = (now - DateTimeOffset.FromUnixTimeMilliseconds(ms)).TotalSeconds;
            _lag.Record(Math.Max(0, lag), new KeyValuePair<string, object?>("queue", queue), new KeyValuePair<string, object?>("replay", replay));
        }
    }

    public long DeadLettered(string queue, long count)
    {
        var previous = _deadLettered.GetValueOrDefault(queue);
        _deadLettered[queue] = count;
        return previous;
    }
}

/// <summary>Counts dead-letter queue messages periodically for the gauge and logs an error when the count changes upwards.</summary>
internal sealed partial class DeadLetterMonitor(
    IRabbitMqConnection rabbit,
    IndexerMetrics metrics,
    IOptions<SearchIndexerOptions> options,
    ILogger<DeadLetterMonitor> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (!settings.Enabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(settings.DeadLetterCheckSeconds));
        do
        {
            try
            {
                var connection = await rabbit.GetAsync(stoppingToken).ConfigureAwait(false);
                foreach (var (queue, _, _) in IndexerTopology.Queues(settings.Queue))
                {
                    var dlq = IndexerTopology.DeadLetterQueue(queue);
                    // A passive declare of a missing queue closes its channel: one throwaway channel per check.
                    await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken).ConfigureAwait(false);
                    var count = (await channel.QueueDeclarePassiveAsync(dlq, stoppingToken).ConfigureAwait(false)).MessageCount;
                    if (metrics.DeadLettered(dlq, count) < count)
                    {
                        LogDeadLetters(logger, count, dlq);
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
#pragma warning disable CA1031 // Monitoring only: a failure must never stop the indexer host; try again next tick.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                // Topology not declared yet or broker down: the consumer reports readiness.
                LogCheckFailed(logger, ex);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "{Count} messages wait in {Queue}; inspect them, then run Search.Indexer redrive.")]
    private static partial void LogDeadLetters(ILogger logger, uint count, string queue);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Dead-letter queue check failed; retrying at the next interval.")]
    private static partial void LogCheckFailed(ILogger logger, Exception exception);
}

/// <summary>Operator commands of Search.Indexer (run instead of the consumer).</summary>
public static class SearchIndexerCommands
{
    /// <summary>Header redrive adds, so lag metrics treat the message as a replay.</summary>
    public const string RedrivenHeader = "x-shweeain-redriven";

    /// <summary>
    /// Moves up to <paramref name="max"/> messages from <c>&lt;queue&gt;.dlq</c> back to <paramref name="queue"/> (one
    /// of the indexer's queues), without the retry and error headers, each confirmed before it is removed from the DLQ.
    /// Returns how many moved. Fix the cause first: a message that fails again returns to the DLQ after its retries.
    /// </summary>
    public static async Task<int> RedriveAsync(IServiceProvider services, string queue, int max, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        var settings = services.GetRequiredService<IOptions<SearchIndexerOptions>>().Value;
        if (!IndexerTopology.Queues(settings.Queue).Any(q => q.Queue == queue))
        {
            throw new ArgumentException($"Unknown indexer queue '{queue}'. Known: {string.Join(", ", IndexerTopology.Queues(settings.Queue).Select(q => q.Queue))}.", nameof(queue));
        }

        var connection = await services.GetRequiredService<IRabbitMqConnection>().GetAsync(cancellationToken).ConfigureAwait(false);
        await using var channel = await connection.CreateChannelAsync(new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true), cancellationToken).ConfigureAwait(false);
        var moved = 0;
        while (moved < max)
        {
            var message = await channel.BasicGetAsync(IndexerTopology.DeadLetterQueue(queue), autoAck: false, cancellationToken).ConfigureAwait(false);
            if (message is null)
            {
                break;
            }

            var properties = new BasicProperties(message.BasicProperties)
            {
                Headers = (message.BasicProperties.Headers ?? new Dictionary<string, object?>())
                    .Where(h => h.Key is not (IndexerTopology.RetryHeader or IndexerTopology.ErrorHeader))
                    .Append(new KeyValuePair<string, object?>(RedrivenHeader, 1))
                    .ToDictionary(h => h.Key, h => h.Value),
                DeliveryMode = DeliveryModes.Persistent,
            };
            await channel.BasicPublishAsync(IndexerTopology.RequeueExchange(settings.Queue), queue, mandatory: true, properties, message.Body, cancellationToken).ConfigureAwait(false);
            await channel.BasicAckAsync(message.DeliveryTag, multiple: false, cancellationToken).ConfigureAwait(false);
            moved++;
        }

        return moved;
    }
}
