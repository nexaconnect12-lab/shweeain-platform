using Microsoft.Extensions.Options;
using ShweEain.Core.Api.Messaging;
using ShweEain.Messaging.Application;

namespace ShweEain.Core.Api.Tests;

/// <summary>Phase 17 security review M3: a person can hold only a few hub connections at once.</summary>
public sealed class HubConnectionLimiterTests
{
    [Fact]
    public void Connections_above_the_limit_are_refused_and_counted_until_they_close()
    {
        var limiter = new HubConnectionLimiter(Options.Create(new MessagingOptions { MaxHubConnectionsPerUser = 2 }));
        Assert.True(limiter.TryAdd("a"));
        Assert.True(limiter.TryAdd("a"));
        Assert.False(limiter.TryAdd("a"));
        Assert.True(limiter.TryAdd("b"));
        Assert.False(limiter.TryAdd(null));

        limiter.Remove("a"); // the refused one closes
        Assert.False(limiter.TryAdd("a"));
        limiter.Remove("a");
        limiter.Remove("a");
        Assert.True(limiter.TryAdd("a"));
        limiter.Remove("a");
        limiter.Remove("a");
        Assert.Equal(0, limiter.OpenFor("a"));
    }
}
