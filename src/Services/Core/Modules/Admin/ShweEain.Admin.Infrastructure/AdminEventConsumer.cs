using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using ShweEain.Admin.Application;
using ShweEain.BuildingBlocks.Infrastructure.Messaging;

namespace ShweEain.Admin.Infrastructure;

/// <summary>Queues of the report consumer: main, delayed retry (back to main after a TTL) and dead letters.</summary>
internal static class AdminTopology
{
    public const string AttemptHeader = "x-shweeain-attempt";
    public const string ErrorHeader = "x-shweeain-error";

    /// <summary>
    /// The delay is part of the name: the broker refuses to redeclare a queue with another delay, and the consumer would
    /// then never start again after a settings change. Messages in the queue of the old delay still return on time.
    /// </summary>
    public static string RetryQueue(string queue, int delaySeconds) => string.Create(CultureInfo.InvariantCulture, $"{queue}.retry.{delaySeconds * 1000}ms");

    /// <summary>
    /// Direct exchange for retries and dead-lettering by queue name. Not the default exchange: write on that one would let
    /// a service publish into any queue on the virtual host, including another service's (K-18).
    /// </summary>
    public static string RequeueExchange(string queue) => queue + ".requeue";

    public static string DeadLetterQueue(string queue) => queue + ".dlq";

    public static async Task DeclareAsync(IChannel channel, AdminEventOptions options, CancellationToken cancellationToken)
    {
        // First: the retry queue dead-letters into it, and the broker checks that exchange when the queue is declared.
        var requeue = RequeueExchange(options.Queue);
        await channel.ExchangeDeclareAsync(requeue, ExchangeType.Direct, durable: true, autoDelete: false, cancellationToken: cancellationToken).ConfigureAwait(false);
        await channel.ExchangeDeclareAsync(EventExchanges.Messaging, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: cancellationToken).ConfigureAwait(false);

        await channel.QueueDeclareAsync(options.Queue, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken).ConfigureAwait(false);
        await channel.QueueBindAsync(options.Queue, EventExchanges.Messaging, AdminEvents.ReportFiled, cancellationToken: cancellationToken).ConfigureAwait(false);
        await channel.QueueDeclareAsync(DeadLetterQueue(options.Queue), durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken).ConfigureAwait(false);
        var retry = new Dictionary<string, object?>
        {
            ["x-message-ttl"] = options.RetryDelaySeconds * 1000,
            ["x-dead-letter-exchange"] = requeue,
            ["x-dead-letter-routing-key"] = options.Queue,
        };
        await channel.QueueDeclareAsync(RetryQueue(options.Queue, options.RetryDelaySeconds), durable: true, exclusive: false, autoDelete: false, retry, cancellationToken: cancellationToken).ConfigureAwait(false);
        foreach (var target in new[] { options.Queue, RetryQueue(options.Queue, options.RetryDelaySeconds), DeadLetterQueue(options.Queue) })
        {
            await channel.QueueBindAsync(target, requeue, target, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
    }
}

/// <summary>
/// Opens report cases from <c>messaging.report_filed</c> (ADR-0018). A malformed message goes to the dead-letter queue at
/// once; a failing one is retried after <c>AdminEvents:RetryDelaySeconds</c>, up to <c>AdminEvents:MaxDeliveryAttempts</c>,
/// then dead-lettered. Intake is idempotent by Messaging's report ID.
/// </summary>
internal sealed partial class AdminEventConsumer(
    IRabbitMqConnection rabbit,
    IServiceScopeFactory scopes,
    AdminEventOptions options,
    ILogger<AdminEventConsumer> logger) : BackgroundService
{
    private IChannel? _consume;
    private IChannel? _publish;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var stopped = await ConnectAsync(stoppingToken).ConfigureAwait(false);
                await stopped.WaitAsync(stoppingToken).ConfigureAwait(false);
                LogStopped(logger);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
#pragma warning disable CA1031 // Reconnected after a pause.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogConnectFailed(logger, ex);
            }

            await CloseAsync().ConfigureAwait(false);
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        await CloseAsync().ConfigureAwait(false);
    }

    private async Task<Task> ConnectAsync(CancellationToken cancellationToken)
    {
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var connection = await rabbit.GetAsync(cancellationToken).ConfigureAwait(false);
        _publish = await connection.CreateChannelAsync(new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true), cancellationToken).ConfigureAwait(false);
        _consume = await connection.CreateChannelAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        _consume.ChannelShutdownAsync += (_, args) =>
        {
            if (args.Initiator != ShutdownInitiator.Application)
            {
                stopped.TrySetResult();
            }

            return Task.CompletedTask;
        };
        await _consume.BasicQosAsync(0, 16, global: false, cancellationToken).ConfigureAwait(false);
        await AdminTopology.DeclareAsync(_consume, options, cancellationToken).ConfigureAwait(false);
        var consumer = new AsyncEventingBasicConsumer(_consume);
        consumer.ReceivedAsync += (_, delivery) => HandleAsync(delivery, cancellationToken);
        consumer.UnregisteredAsync += (_, _) =>
        {
            stopped.TrySetResult();
            return Task.CompletedTask;
        };
        await _consume.BasicConsumeAsync(options.Queue, autoAck: false, consumer, cancellationToken).ConfigureAwait(false);
        LogConsuming(logger, options.Queue);
        return stopped.Task;
    }

    internal async Task HandleAsync(BasicDeliverEventArgs delivery, CancellationToken cancellationToken)
    {
        var channel = _consume!;
        string? target = null;
        string? error = null;
        var attempt = Attempt(delivery.BasicProperties) + 1;
        try
        {
            if (delivery.Body.Length > options.MaxMessageBytes)
            {
                throw new InvalidAdminEventException("Message too large.");
            }

            if (AdminEvents.Parse(delivery.Body) is { } report)
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<AdminService>().IngestMessageReportAsync(report, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (InvalidAdminEventException ex)
        {
            LogInvalid(logger, ex, delivery.BasicProperties.MessageId);
            (target, error) = (AdminTopology.DeadLetterQueue(options.Queue), "invalid: " + ex.Message);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            target = attempt < options.MaxDeliveryAttempts ? AdminTopology.RetryQueue(options.Queue, options.RetryDelaySeconds) : AdminTopology.DeadLetterQueue(options.Queue);
            error = ex.GetType().Name;
            LogFailed(logger, ex, delivery.BasicProperties.MessageId, attempt, target);
        }

        try
        {
            if (target is not null)
            {
                var properties = new BasicProperties(delivery.BasicProperties)
                {
                    Headers = new Dictionary<string, object?>(delivery.BasicProperties.Headers ?? new Dictionary<string, object?>())
                    {
                        [AdminTopology.AttemptHeader] = attempt,
                        [AdminTopology.ErrorHeader] = error!.Length <= 200 ? error : error[..200],
                    },
                    DeliveryMode = DeliveryModes.Persistent,
                };
                await _publish!.BasicPublishAsync(AdminTopology.RequeueExchange(options.Queue), target, mandatory: true, properties, delivery.Body.ToArray(), cancellationToken).ConfigureAwait(false);
            }

            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            LogSettleFailed(logger, ex, delivery.BasicProperties.MessageId);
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

    /// <summary>The attempt header comes from the broker and is not trusted: only an integer counts.</summary>
    internal static int Attempt(IReadOnlyBasicProperties properties)
    {
        var raw = properties.Headers is { } headers && headers.TryGetValue(AdminTopology.AttemptHeader, out var value) ? value : null;
        long count = raw switch
        {
            int i => i,
            long l => l,
            short s => s,
            byte b => b,
            _ => 0,
        };
        return (int)Math.Clamp(count, 0, 1000);
    }

    private async Task CloseAsync()
    {
        foreach (var channel in new[] { _consume, _publish })
        {
            if (channel is not null)
            {
                await channel.DisposeAsync().ConfigureAwait(false);
            }
        }

        (_consume, _publish) = (null, null);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Report consumer listening on {Queue}.")]
    private static partial void LogConsuming(ILogger logger, string queue);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The broker stopped the report consumer; restarting.")]
    private static partial void LogStopped(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Connecting the report consumer to RabbitMQ failed; retrying.")]
    private static partial void LogConnectFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Event {MessageId} is invalid and was dead-lettered.")]
    private static partial void LogInvalid(ILogger logger, Exception exception, string? messageId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Event {MessageId} failed (attempt {Attempt}); forwarded to {Target}.")]
    private static partial void LogFailed(ILogger logger, Exception exception, string? messageId, int attempt, string target);

    [LoggerMessage(Level = LogLevel.Error, Message = "Event {MessageId} could not be forwarded or acknowledged; requeued.")]
    private static partial void LogSettleFailed(ILogger logger, Exception exception, string? messageId);
}
