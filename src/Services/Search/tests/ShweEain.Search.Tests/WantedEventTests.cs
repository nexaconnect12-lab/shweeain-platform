using System.Text;
using System.Text.Json;
using ShweEain.Search.Application;

namespace ShweEain.Search.Tests;

/// <summary>The Wanted request replica's event contract (ADR-0016): strict, validated with the search filter rules.</summary>
public sealed class WantedEventTests
{
    private static readonly SearchOptions Options = new() { DefaultCountryCode = "SG" };
    private static readonly Guid Request = Guid.NewGuid();
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private static readonly string[] Castle = ["castle"];

    private static byte[] Event(string type, object data, Guid? aggregate = null, int version = 1, long aggregateVersion = 3) => JsonSerializer.SerializeToUtf8Bytes(new
    {
        eventId = Guid.NewGuid(),
        eventType = type,
        eventVersion = version,
        occurredAt = DateTimeOffset.UnixEpoch,
        aggregateId = aggregate ?? Request,
        aggregateVersion,
        correlationId = (string?)null,
        priority = "normal",
        data,
    }, Web);

    private static object Published(object? filter = null, Guid? requestId = null, string country = "SG") => new
    {
        requestId = requestId ?? Request,
        ownerId = Guid.NewGuid(),
        countryCode = country,
        publishedAt = DateTimeOffset.UnixEpoch,
        expiresAt = DateTimeOffset.UnixEpoch.AddDays(30),
        filter = filter ?? new { filterVersion = 1, country, price = new { basis = "per_room", max = 900 }, roomTypes = new[] { "common" }, sort = "price_asc" },
    };

    [Fact]
    public async Task A_published_request_is_stored_normalised_without_sort()
    {
        var writer = new Writer();
        var outcome = await new WantedEventProcessor(writer, Options).HandleAsync(Event(WantedEventProcessor.Published, Published()), default);

        Assert.Equal(IndexOutcome.Applied, outcome);
        var replica = writer.Upserted!;
        Assert.Equal(Request, replica.RequestId);
        Assert.Equal(3, writer.Version);
        Assert.Equal("per_room", replica.PriceBasis);
        Assert.Equal(900m, replica.PriceMax);
        Assert.Null(replica.Filter.Sort);
        Assert.Equal("SG", replica.Filter.Country);
    }

    [Fact]
    public async Task A_withdrawn_request_is_withdrawn_and_other_events_are_ignored()
    {
        var writer = new Writer();
        var processor = new WantedEventProcessor(writer, Options);
        Assert.Equal(IndexOutcome.Applied, await processor.HandleAsync(Event(WantedEventProcessor.Withdrawn, new { requestId = Request }), default));
        Assert.Equal(Request, writer.Withdrawn);
        Assert.Equal(IndexOutcome.Ignored, await processor.HandleAsync(Event("wanted.something_else", new { }), default));
        Assert.Equal(IndexOutcome.Ignored, await processor.HandleAsync(Event(WantedEventProcessor.Published, Published(), version: 2), default));
    }

    [Fact]
    public async Task Malformed_events_and_invalid_filters_are_refused()
    {
        var processor = new WantedEventProcessor(new Writer(), Options);
        await Assert.ThrowsAsync<InvalidWantedEventException>(() => processor.HandleAsync(Encoding.UTF8.GetBytes("nope"), default));
        await Assert.ThrowsAsync<InvalidWantedEventException>(() => processor.HandleAsync(Event(WantedEventProcessor.Published, Published(requestId: Guid.NewGuid())), default));
        await Assert.ThrowsAsync<InvalidWantedEventException>(() => processor.HandleAsync(Event(WantedEventProcessor.Published, Published(new { filterVersion = 1, country = "SG" }, country: "MY")), default));
        await Assert.ThrowsAsync<InvalidWantedEventException>(() => processor.HandleAsync(
            Event(WantedEventProcessor.Published, Published(new { filterVersion = 1, country = "SG", roomTypes = Castle })), default));
        await Assert.ThrowsAsync<InvalidWantedEventException>(() => processor.HandleAsync(
            Event(WantedEventProcessor.Published, Published(new { filterVersion = 1, country = "SG", unknownField = 1 })), default));
        await Assert.ThrowsAsync<InvalidWantedEventException>(() => processor.HandleAsync(Event(WantedEventProcessor.Withdrawn, new { requestId = Request }, aggregateVersion: 0), default));
    }

    private sealed class Writer : IWantedReplicaWriter
    {
        public WantedReplica? Upserted { get; private set; }

        public long Version { get; private set; }

        public Guid? Withdrawn { get; private set; }

        public Task<IndexOutcome> UpsertAsync(WantedReplica replica, long version, CancellationToken cancellationToken)
        {
            (Upserted, Version) = (replica, version);
            return Task.FromResult(IndexOutcome.Applied);
        }

        public Task<IndexOutcome> WithdrawAsync(Guid requestId, long version, CancellationToken cancellationToken)
        {
            Withdrawn = requestId;
            return Task.FromResult(IndexOutcome.Applied);
        }
    }
}
