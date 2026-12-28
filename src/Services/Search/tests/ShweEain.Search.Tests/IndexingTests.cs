using System.Text.Json;
using System.Text.Json.Nodes;
using ShweEain.Search.Application;

namespace ShweEain.Search.Tests;

public sealed class IndexingTests
{
    private static readonly DateTimeOffset Published = new(2026, 12, 10, 2, 0, 0, TimeSpan.Zero);
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    internal static ListingSnapshotContract Snapshot(
        Guid? id = null,
        string state = "active",
        string depositStatus = "required",
        decimal? depositAmount = 1000m,
        decimal? depositMonths = null,
        string agentFeeStatus = "none",
        decimal? agentFeeAmount = null,
        string utilitiesStatus = "separate",
        decimal? utilitiesAmount = 80m,
        DateTimeOffset? publishedAt = null,
        DateTimeOffset? repostedAt = null,
        string? titleMy = null) =>
        new(
            id ?? Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), "SG", state,
            new PointContract(1.3, 103.8), "990001", "condo", "not_applicable", 80m, "no", 1, "whole_room",
            [new RoomContract(Guid.CreateVersion7(), "master", "attached", "queen", "full", 2), new RoomContract(Guid.CreateVersion7(), "common", "shared", "single", "full", 1)],
            new PriceContract(1000m, "SGD", "per_room", "monthly"),
            depositStatus, depositAmount, depositMonths, agentFeeStatus, agentFeeAmount, utilitiesStatus, utilitiesAmount,
            2, 1, 1, new DateOnly(2027, 1, 1), 6, null, "full", "not_allowed", "allowed", "unknown", [3, 1, 3],
            titleMy, "Bright room", publishedAt ?? Published, Published.AddDays(30), repostedAt, 0, null, Published);

    private static byte[] Envelope(string type, Guid id, long version, object data, int eventVersion = 1) =>
        JsonSerializer.SerializeToUtf8Bytes(new
        {
            EventId = Guid.CreateVersion7(),
            EventType = type,
            EventVersion = eventVersion,
            OccurredAt = Published,
            AggregateId = id,
            AggregateVersion = version,
            CorrelationId = (string?)null,
            CountryCode = "SG",
            Priority = "normal",
            Data = data,
        }, Web);

    [Fact]
    public void Projection_keeps_unknown_costs_unknown_and_derives_month_based_deposits()
    {
        var known = ListingIndexProjection.Build(Snapshot());
        var derived = ListingIndexProjection.Build(Snapshot(depositAmount: null, depositMonths: 1.5m));
        var unknownDeposit = ListingIndexProjection.Build(Snapshot(depositStatus: "unknown", depositAmount: null));
        var unknownFee = ListingIndexProjection.Build(Snapshot(agentFeeStatus: "required", agentFeeAmount: null));
        var noDeposit = ListingIndexProjection.Build(Snapshot(depositStatus: "none", depositAmount: null, utilitiesStatus: "included", utilitiesAmount: null));

        Assert.Equal(2000m, known.EstMoveInTotal);
        Assert.Equal(1080m, known.EstMonthlyTotal);
        Assert.True(known.CostEstimateComplete);
        Assert.Equal(1500m, derived.DepositAmount);
        Assert.True(derived.DepositAmountDerived);
        Assert.Equal(2500m, derived.EstMoveInTotal);
        Assert.Null(unknownDeposit.EstMoveInTotal);
        Assert.False(unknownDeposit.CostEstimateComplete);
        Assert.Null(unknownFee.EstMoveInTotal);
        Assert.Equal(1000m, noDeposit.EstMoveInTotal);
        Assert.Equal(1000m, noDeposit.EstMonthlyTotal);
    }

    [Fact]
    public void Projection_lists_every_room_value_and_defaults_profile_and_media_fields()
    {
        var doc = ListingIndexProjection.Build(Snapshot());
        Assert.Equal(["common", "master"], doc.RoomTypes);
        Assert.Equal(["attached", "shared"], doc.BathroomTypes);
        Assert.Equal(["full"], doc.Furnishings);
        Assert.Equal([1, 3], doc.AmenityIds);
        Assert.Equal("unknown", doc.AdvertiserType);
        Assert.False(doc.ContactVerified);
        Assert.Equal(0, doc.PhotoCount);
    }

    [Fact]
    public void Photos_from_the_snapshot_give_the_count_the_cover_and_completeness()
    {
        // Phase 13: the listing's ordered photo list travels in its snapshot; the first photo is the cover.
        Guid[] photos = [Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7()];
        var without = ListingIndexProjection.Build(Snapshot());
        var with = ListingIndexProjection.Build(Snapshot() with { PhotoIds = photos });
        Assert.Null(without.CoverPhotoId);
        Assert.Equal(3, with.PhotoCount);
        Assert.Equal(photos[0], with.CoverPhotoId);
        Assert.Equal(photos, with.PhotoIds);
        Assert.Empty(without.PhotoIds!);
        Assert.True(with.CompletenessScore > without.CompletenessScore);
        Assert.Null(ListingIndexProjection.Build(Snapshot() with { PhotoIds = [] }).CoverPhotoId);
    }

    [Fact]
    public void Listed_time_follows_a_repost()
    {
        Assert.Equal(Published, ListingIndexProjection.Build(Snapshot()).ListedAt);
        Assert.Equal(Published.AddDays(3), ListingIndexProjection.Build(Snapshot(repostedAt: Published.AddDays(3))).ListedAt);
    }

    [Fact]
    public void Completeness_rewards_known_facts_and_both_languages()
    {
        var partial = ListingIndexProjection.Completeness(Snapshot(), photoCount: 0);
        var bilingual = ListingIndexProjection.Completeness(Snapshot(titleMy: "အခန်း"), photoCount: 0);
        var withPhotos = ListingIndexProjection.Completeness(Snapshot(titleMy: "အခန်း"), photoCount: 9);
        Assert.InRange(partial, 0.5, 0.7);
        Assert.Equal(partial + 0.1, bilingual, 4);
        Assert.Equal(bilingual + 0.2, withPhotos, 4);
    }

    [Fact]
    public void Active_snapshot_without_publication_time_is_invalid()
    {
        var snapshot = Snapshot() with { PublishedAt = null };
        Assert.Throws<InvalidListingEventException>(() => ListingIndexProjection.Build(snapshot));
    }

    [Fact]
    public async Task Snapshot_events_upsert_and_visibility_events_remove()
    {
        var writer = new FakeWriter();
        var processor = new ListingEventProcessor(writer);
        var snapshot = Snapshot();

        Assert.Equal(IndexOutcome.Applied, await processor.HandleAsync(Envelope("listing.published", snapshot.ListingId, 2, new { Snapshot = snapshot, Extras = (object?)null }), CancellationToken.None));
        Assert.Equal(IndexOutcome.Applied, await processor.HandleAsync(Envelope("listing.paused", snapshot.ListingId, 3, new { ListingId = snapshot.ListingId, ReasonCode = (string?)null }), CancellationToken.None));
        Assert.Equal(IndexOutcome.Applied, await processor.HandleAsync(Envelope("listing.updated", snapshot.ListingId, 4, new { Snapshot = snapshot with { State = "paused" }, Extras = (object?)null }), CancellationToken.None));
        Assert.Equal(IndexOutcome.Ignored, await processor.HandleAsync(Envelope("listing.duplicate_suspected", snapshot.ListingId, 5, new { }), CancellationToken.None));

        // Phase 14: an edit held for review hides the listing; the reminder is not for search.
        Assert.Equal(IndexOutcome.Applied, await processor.HandleAsync(Envelope("listing.held_for_review", snapshot.ListingId, 6, new { ListingId = snapshot.ListingId, ReasonCode = (string?)null }), CancellationToken.None));
        Assert.Equal(IndexOutcome.Ignored, await processor.HandleAsync(Envelope("listing.expiry_reminder_due", snapshot.ListingId, 7, new { ListingId = snapshot.ListingId }), CancellationToken.None));

        Assert.Equal([("upsert", 2L), ("remove", 3L), ("remove", 4L), ("remove", 6L)], writer.Calls);
    }

    [Fact]
    public async Task Malformed_or_incompatible_events_are_invalid()
    {
        var processor = new ListingEventProcessor(new FakeWriter());
        var snapshot = Snapshot();
        var missingPrice = JsonSerializer.SerializeToNode(snapshot, Web)!.AsObject();
        missingPrice.Remove("price");
        var nullState = JsonSerializer.SerializeToNode(snapshot, Web)!.AsObject();
        nullState["state"] = null;

        byte[][] bodies =
        [
            "not json"u8.ToArray(),
            Envelope("listing.published", snapshot.ListingId, 2, new { Snapshot = missingPrice, Extras = (object?)null }),
            Envelope("listing.published", snapshot.ListingId, 2, new { Snapshot = nullState, Extras = (object?)null }),
            Envelope("listing.published", Guid.CreateVersion7(), 2, new { Snapshot = snapshot, Extras = (object?)null }),
            Envelope("listing.published", snapshot.ListingId, 2, new { Snapshot = snapshot with { CountryCode = "MM" }, Extras = (object?)null }),
            Envelope("listing.published", snapshot.ListingId, 2, new { Snapshot = snapshot with { Price = snapshot.Price with { Basis = "per_week" } }, Extras = (object?)null }),
            Envelope("listing.published", snapshot.ListingId, 2, new { Snapshot = snapshot with { Rooms = [] }, Extras = (object?)null }),
            Envelope("listing.published", snapshot.ListingId, 2, new { Snapshot = snapshot with { Location = new PointContract(91, 103.8) }, Extras = (object?)null }),
            Envelope("listing.published", snapshot.ListingId, 2, new { Snapshot = snapshot with { TitleEn = new string('x', 201) }, Extras = (object?)null }),
            Envelope("listing.published", snapshot.ListingId, 2, new { Snapshot = snapshot with { CookingPolicy = "sometimes" }, Extras = (object?)null }),
        ];
        foreach (var body in bodies)
        {
            await Assert.ThrowsAsync<InvalidListingEventException>(() => processor.HandleAsync(body, CancellationToken.None));
        }
    }

    [Fact]
    public async Task Unknown_event_versions_are_ignored_not_dead_lettered()
    {
        var writer = new FakeWriter();
        var processor = new ListingEventProcessor(writer);
        var snapshot = Snapshot();
        var outcome = await processor.HandleAsync(Envelope("listing.published", snapshot.ListingId, 2, new { Snapshot = snapshot, Extras = (object?)null }, eventVersion: 2), CancellationToken.None);
        Assert.Equal(IndexOutcome.Ignored, outcome);
        Assert.Empty(writer.Calls);
    }

    private sealed class FakeWriter : IListingIndexWriter
    {
        public List<(string, long)> Calls { get; } = [];

        public Task<IndexOutcome> UpsertAsync(ListingIndexDocument document, long version, CancellationToken cancellationToken)
        {
            Calls.Add(("upsert", version));
            return Task.FromResult(IndexOutcome.Applied);
        }

        public Task<IndexOutcome> RemoveAsync(Guid listingId, long version, CancellationToken cancellationToken)
        {
            Calls.Add(("remove", version));
            return Task.FromResult(IndexOutcome.Applied);
        }
    }
}
