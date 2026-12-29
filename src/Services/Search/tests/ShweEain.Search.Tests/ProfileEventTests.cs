using System.Text;
using System.Text.Json;
using ShweEain.Search.Application;

namespace ShweEain.Search.Tests;

/// <summary>Profile events into the block and advertiser replicas (K-40, K-38) and the server-only viewer field.</summary>
public sealed class ProfileEventTests
{
    private static readonly Guid User = Guid.CreateVersion7();
    private static readonly Guid Other = Guid.CreateVersion7();

    [Fact]
    public void Clients_cannot_set_the_viewer_through_the_filter_json()
    {
        // [JsonIgnore]: the member is dropped, never bound (Search.Api sets the viewer from the token only).
        Assert.Null(JsonSerializer.Deserialize<SearchFilter>($$"""{ "viewerId": "{{User}}" }""", SearchJson.Options)!.ViewerId);
        Assert.DoesNotContain("viewer", JsonSerializer.Serialize(new SearchFilter { ViewerId = User }, SearchJson.Options), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(SearchFilterValidator.Hash(new SearchFilter()), SearchFilterValidator.Hash(new SearchFilter { ViewerId = User }));
    }

    [Fact]
    public async Task A_block_list_snapshot_is_passed_on_with_its_version()
    {
        var writer = new RecordingWriter();
        var outcome = await new ProfileEventProcessor(writer).HandleAsync(Envelope("profile.blocks_changed", User, 3, new { userId = User, blockedUserIds = new[] { Other, Other } }), default);
        Assert.Equal(IndexOutcome.Applied, outcome);
        Assert.Equal(("replace", User, 3L, 1), writer.Calls.Single());
    }

    [Fact]
    public async Task An_account_deletion_is_passed_on()
    {
        var writer = new RecordingWriter();
        await new ProfileEventProcessor(writer).HandleAsync(Envelope("profile.account_deleted", User, 4, new { userId = User }), default);
        Assert.Equal(("delete", User, 4L, 0), writer.Calls.Single());
    }

    private static readonly string[] Channels = ["whatsapp", "phone", "phone"];

    [Fact]
    public async Task An_advertiser_change_is_passed_on()
    {
        var writer = new RecordingWriter();
        var outcome = await new ProfileEventProcessor(writer).HandleAsync(
            Envelope("profile.advertiser_changed", User, 5, new { userId = User, advertiserType = "agent", contactVerified = true, verifiedChannels = Channels }), default);
        Assert.Equal(IndexOutcome.Applied, outcome);
        Assert.Equal(("advertiser:agent:phone,whatsapp", User, 5L, 0), writer.Calls.Single());
    }

    [Fact]
    public async Task An_older_event_that_only_says_contact_verified_earns_no_badge()
    {
        // Written before K-79, when a confirmed e-mail address was enough.
        var writer = new RecordingWriter();
        await new ProfileEventProcessor(writer).HandleAsync(
            Envelope("profile.advertiser_changed", User, 5, new { userId = User, advertiserType = "owner", contactVerified = true }), default);
        Assert.Equal(("advertiser:owner:", User, 5L, 0), writer.Calls.Single());
    }

    [Fact]
    public async Task Other_event_types_and_versions_are_ignored()
    {
        var writer = new RecordingWriter();
        var processor = new ProfileEventProcessor(writer);
        Assert.Equal(IndexOutcome.Ignored, await processor.HandleAsync(Envelope("profile.advertiser_type_changed", User, 1, new { userId = User }), default));
        Assert.Equal(IndexOutcome.Ignored, await processor.HandleAsync(Envelope("profile.blocks_changed", User, 1, new { userId = User, blockedUserIds = Array.Empty<Guid>() }, eventVersion: 2), default));
        Assert.Empty(writer.Calls);
    }

    public static TheoryData<string> Malformed() => new()
    {
        "not json",
        Encoding.UTF8.GetString(Envelope("profile.blocks_changed", User, 0, new { userId = User, blockedUserIds = Array.Empty<Guid>() }).Span),
        Encoding.UTF8.GetString(Envelope("profile.blocks_changed", User, 1, new { userId = Other, blockedUserIds = Array.Empty<Guid>() }).Span),
        Encoding.UTF8.GetString(Envelope("profile.blocks_changed", User, 1, new { userId = User, blockedUserIds = new[] { User } }).Span),
        Encoding.UTF8.GetString(Envelope("profile.blocks_changed", User, 1, new { userId = User, blockedUserIds = new[] { Guid.Empty } }).Span),
        Encoding.UTF8.GetString(Envelope("profile.blocks_changed", User, 1, new { userId = User }).Span),
        Encoding.UTF8.GetString(Envelope("profile.account_deleted", User, 1, new { userId = Other }).Span),
        Encoding.UTF8.GetString(Envelope("profile.advertiser_changed", User, 1, new { userId = User, advertiserType = "unknown", contactVerified = false }).Span),
        Encoding.UTF8.GetString(Envelope("profile.advertiser_changed", User, 1, new { userId = User, advertiserType = "landlord", contactVerified = false }).Span),
        Encoding.UTF8.GetString(Envelope("profile.advertiser_changed", User, 1, new { userId = Other, advertiserType = "owner", contactVerified = false }).Span),
        Encoding.UTF8.GetString(Envelope("profile.advertiser_changed", User, 1, new { userId = User, advertiserType = "owner" }).Span),
        Encoding.UTF8.GetString(Envelope("profile.blocks_changed", User, 1, new { userId = User, blockedUserIds = Enumerable.Range(0, ProfileEventProcessor.MaxBlocks + 1).Select(_ => Guid.NewGuid()).ToArray() }).Span),
    };

    [Theory]
    [MemberData(nameof(Malformed))]
    public async Task Malformed_events_are_refused_for_the_dead_letter_queue(string body)
    {
        var writer = new RecordingWriter();
        await Assert.ThrowsAsync<InvalidProfileEventException>(() => new ProfileEventProcessor(writer).HandleAsync(Encoding.UTF8.GetBytes(body), default));
        Assert.Empty(writer.Calls);
    }

    private static ReadOnlyMemory<byte> Envelope(string type, Guid aggregate, long version, object data, int eventVersion = 1) =>
        JsonSerializer.SerializeToUtf8Bytes(new
        {
            eventId = Guid.CreateVersion7(),
            eventType = type,
            eventVersion,
            occurredAt = DateTimeOffset.UtcNow,
            aggregateId = aggregate,
            aggregateVersion = version,
            correlationId = (string?)null,
            priority = "normal",
            data,
        });

    private sealed class RecordingWriter : IUserBlockWriter
    {
        public List<(string Kind, Guid User, long Version, int Count)> Calls { get; } = [];

        public Task<IndexOutcome> ReplaceBlocksAsync(Guid userId, long version, IReadOnlyCollection<Guid> blockedUserIds, CancellationToken cancellationToken)
        {
            Calls.Add(("replace", userId, version, blockedUserIds.Count));
            return Task.FromResult(IndexOutcome.Applied);
        }

        public Task<IndexOutcome> DeleteUserAsync(Guid userId, long version, CancellationToken cancellationToken)
        {
            Calls.Add(("delete", userId, version, 0));
            return Task.FromResult(IndexOutcome.Applied);
        }

        public Task<IndexOutcome> ApplyAdvertiserAsync(Guid userId, long version, string advertiserType, IReadOnlyCollection<string> verifiedChannels, CancellationToken cancellationToken)
        {
            Calls.Add(($"advertiser:{advertiserType}:{string.Join(',', verifiedChannels)}", userId, version, 0));
            return Task.FromResult(IndexOutcome.Applied);
        }
    }
}
