using System.Collections.Concurrent;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.SignalR;
using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.Messaging.Application;

namespace ShweEain.Core.Api.Messaging;

/// <summary>
/// Live messaging updates (ADR-0017): the server sends <c>message</c> and <c>read</c> events to a person's connected
/// apps. Apps call nothing on the hub; every change goes through the HTTP API, which checks blocks and limits.
/// </summary>
internal sealed class MessagingHub(HubConnectionLimiter limiter) : Hub
{
    public const string Path = "/messaging/v1/hub";

    public override Task OnConnectedAsync()
    {
        if (!limiter.TryAdd(Context.UserIdentifier))
        {
            // Too many at once for this person (T-84): the newest connection is closed; the app falls back to refreshing.
            Context.Abort();
        }

        return base.OnConnectedAsync();
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        limiter.Remove(Context.UserIdentifier);
        return base.OnDisconnectedAsync(exception);
    }
}

/// <summary>Counts each person's open hub connections in this process and refuses more than <see cref="MessagingOptions.MaxHubConnectionsPerUser"/>.</summary>
internal sealed class HubConnectionLimiter(IOptions<MessagingOptions> options)
{
    private readonly ConcurrentDictionary<string, int> _open = new(StringComparer.Ordinal);

    public bool TryAdd(string? userId)
    {
        if (userId is null)
        {
            return false;
        }

        var max = options.Value.MaxHubConnectionsPerUser;
        while (true)
        {
            var current = _open.GetOrAdd(userId, 0);
            if (current >= max)
            {
                // Counted anyway, so the matching disconnect keeps the count right.
                _open.AddOrUpdate(userId, 1, (_, n) => n + 1);
                return false;
            }

            if (_open.TryUpdate(userId, current + 1, current))
            {
                return true;
            }
        }
    }

    public void Remove(string? userId)
    {
        if (userId is null)
        {
            return;
        }

        while (_open.TryGetValue(userId, out var current))
        {
            if (current <= 1 ? _open.TryRemove(new KeyValuePair<string, int>(userId, current)) : _open.TryUpdate(userId, current - 1, current))
            {
                return;
            }
        }
    }

    public int OpenFor(string userId) => _open.TryGetValue(userId, out var n) ? n : 0;
}

/// <summary>Addresses connections by the token subject (the user ID); the default provider reads a claim we do not map.</summary>
internal sealed class SubjectUserIdProvider : IUserIdProvider
{
    public string? GetUserId(HubConnectionContext connection) =>
        connection.User.FindFirst(KeycloakClaims.Subject)?.Value is { } subject && Guid.TryParse(subject, out var id) ? id.ToString() : null;
}

internal static class MessagingHubExtensions
{
    public static WebApplicationBuilder AddMessagingHub(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var maxReceive = builder.Configuration.GetValue($"{MessagingOptions.SectionName}:HubMaxReceiveBytes", 4096);
        builder.Services.AddSignalR(o =>
        {
            o.EnableDetailedErrors = false;
            o.MaximumReceiveMessageSize = maxReceive;
        });
        builder.Services.AddSingleton<IUserIdProvider, SubjectUserIdProvider>();
        builder.Services.AddSingleton<HubConnectionLimiter>();
        builder.Services.AddSingleton<IMessagingLiveNotifier, HubLiveNotifier>();
        return builder;
    }

    /// <summary>
    /// WebSockets only, no negotiation round trip: the app sends its token in the <c>Authorization</c> header of the
    /// upgrade request, never in the URL (so it is never logged). The connection closes when the token expires.
    /// </summary>
    public static IEndpointRouteBuilder MapMessagingHub(this IEndpointRouteBuilder app)
    {
        app.MapHub<MessagingHub>(MessagingHub.Path, o =>
        {
            o.Transports = HttpTransportType.WebSockets;
            o.CloseOnAuthenticationExpiration = true;
        }).RequirePermission(Permissions.MessagingUse).RequireRateLimiting(MessagingEndpoints.ConnectPolicy);
        return app;
    }
}
