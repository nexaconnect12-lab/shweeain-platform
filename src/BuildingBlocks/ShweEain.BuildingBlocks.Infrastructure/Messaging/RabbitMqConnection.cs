using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace ShweEain.BuildingBlocks.Infrastructure.Messaging;

/// <summary>Exchange names of the integration-event contract (DOMAIN_EVENTS.md §3). All are durable topic exchanges.</summary>
public static class EventExchanges
{
    public const string Listing = "listing.events";

    public const string Location = "location.events";

    public const string Profile = "profile.events";

    /// <summary>Room Wanted requests published and withdrawn (Phase 16, ADR-0016).</summary>
    public const string Wanted = "wanted.events";

    /// <summary>Saved-search and Room Wanted alerts from the Search service's matcher (Phase 16, ADR-0016).</summary>
    public const string Alert = "alert.events";

    /// <summary>New chat messages (Phase 17, ADR-0017); the text never leaves the Messaging module.</summary>
    public const string Messaging = "messaging.events";
}

/// <summary>
/// One long-lived RabbitMQ connection per process (connections are expensive; channels are cheap). Opened on first
/// use, so a service starts even while the broker is down; the client's automatic recovery restores it after a
/// network failure. Callers create their own channels and must not share a channel between threads.
/// </summary>
public interface IRabbitMqConnection
{
    Task<IConnection> GetAsync(CancellationToken cancellationToken);
}

internal sealed class RabbitMqConnection(IOptions<RabbitMqOptions> options, IHostEnvironment environment) : IRabbitMqConnection, IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IConnection? _connection;

    public async Task<IConnection> GetAsync(CancellationToken cancellationToken)
    {
        // A connection closed by the network or broker is being restored by automatic recovery; replacing it would
        // close every other caller's channels.
        if (_connection is not null && (_connection.IsOpen || _connection.CloseReason?.Initiator != ShutdownInitiator.Application))
        {
            return _connection;
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_connection is not null && (_connection.IsOpen || _connection.CloseReason?.Initiator != ShutdownInitiator.Application))
            {
                return _connection;
            }

            if (_connection is not null)
            {
                await _connection.DisposeAsync().ConfigureAwait(false);
                _connection = null;
            }

            var factory = options.Value.CreateConnectionFactory(environment.ApplicationName, recover: true);
            _connection = await factory.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
            return _connection;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            await _connection.DisposeAsync().ConfigureAwait(false);
        }

        _gate.Dispose();
    }
}
