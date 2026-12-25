using System.Text.Json;
using ShweEain.Wanted.Application;
using ShweEain.Wanted.Domain;
using static ShweEain.Wanted.Tests.WantedAdTests;

namespace ShweEain.Wanted.Tests;

/// <summary>The events Search keeps its request replica from (ADR-0016).</summary>
public sealed class WantedEventsTests
{
    private static readonly IReadOnlySet<WantedReviewReason> Clean = new HashSet<WantedReviewReason>();

    private static WantedAd Post(WantedKind kind = WantedKind.RoomWanted) =>
        WantedAd.Post(Guid.NewGuid(), Guid.NewGuid(), "SG", kind,
            kind == WantedKind.ExistingTenantSeeking ? Content(listing: Guid.NewGuid()) : Content(Criteria(kind == WantedKind.GroupSeeking ? 2 : 1)), Clean, Now, Flagged);

    [Fact]
    public void An_active_request_is_published_with_its_criteria_as_a_search_filter()
    {
        var ad = Post(WantedKind.GroupSeeking);
        var message = WantedEvents.For(ad, removed: false);

        Assert.Equal(WantedEvents.Published, message.EventType);
        Assert.Equal(ad.Id, message.AggregateId);
        Assert.Equal(ad.Version, message.AggregateVersion);
        var envelope = JsonDocument.Parse(message.Payload).RootElement;
        Assert.Equal(WantedEvents.Published, envelope.GetProperty("eventType").GetString());
        Assert.True(envelope.TryGetProperty("correlationId", out _));
        var data = envelope.GetProperty("data");
        Assert.Equal(ad.OwnerId, data.GetProperty("ownerId").GetGuid());
        var filter = data.GetProperty("filter");
        Assert.Equal(1, filter.GetProperty("filterVersion").GetInt32());
        Assert.Equal("SG", filter.GetProperty("country").GetString());
        Assert.Equal([101], filter.GetProperty("location").GetProperty("stations").EnumerateArray().Select(e => e.GetInt32()));
        Assert.Equal(800, filter.GetProperty("location").GetProperty("maxDistanceM").GetInt32());
        Assert.Equal("per_person", filter.GetProperty("price").GetProperty("basis").GetString());
        Assert.Equal(900m, filter.GetProperty("price").GetProperty("max").GetDecimal());
        Assert.Equal(2, filter.GetProperty("groupSize").GetInt32());
        Assert.Equal(["common"], filter.GetProperty("roomTypes").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal("2027-02-01", filter.GetProperty("availability").GetProperty("moveIn").GetString());
        Assert.Equal(7, filter.GetProperty("availability").GetProperty("flexibleDays").GetInt32());
    }

    [Fact]
    public void Preferred_amenities_are_a_wish_and_never_reach_the_filter()
    {
        var criteria = WantedCriteria.Create([], [], null, Budget.Create(900, "SGD", PriceBasis.PerRoom), null, [], [], [], [], 1, null, new DateOnly(2027, 2, 1), 0, null, [3, 7]);
        var ad = WantedAd.Post(Guid.NewGuid(), Guid.NewGuid(), "SG", WantedKind.RoomWanted, Content(criteria), Clean, Now, Flagged);
        var message = WantedEvents.For(ad, removed: false);
        Assert.Equal(WantedEvents.Published, message.EventType);
        Assert.DoesNotContain("amenit", message.Payload, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Areas_are_sent_as_a_location_with_or_without_stations()
    {
        static JsonElement Location(int[] stations, int? distance)
        {
            var criteria = WantedCriteria.Create(stations, [], distance, Budget.Create(900, "SGD", PriceBasis.PerRoom), null, [], [], [], [], 1, null, new DateOnly(2027, 2, 1), 0, null, null, [12, 5, 12]);
            Assert.Equal([5, 12], criteria.AreaIds);
            var ad = WantedAd.Post(Guid.NewGuid(), Guid.NewGuid(), "SG", WantedKind.RoomWanted, Content(criteria), Clean, Now, Flagged);
            return JsonDocument.Parse(WantedEvents.For(ad, removed: false).Payload).RootElement.GetProperty("data").GetProperty("filter").GetProperty("location");
        }

        var only = Location([], null);
        Assert.Equal([5, 12], only.GetProperty("areas").EnumerateArray().Select(e => e.GetInt32()));
        Assert.Equal(JsonValueKind.Null, only.GetProperty("stations").ValueKind);
        Assert.Equal(JsonValueKind.Null, only.GetProperty("maxDistanceM").ValueKind);
        var both = Location([101], 800);
        Assert.Equal([101], both.GetProperty("stations").EnumerateArray().Select(e => e.GetInt32()));
        Assert.Equal(2, both.GetProperty("areas").GetArrayLength());

        // A walking distance is from a station, so areas alone cannot have one.
        Assert.Equal("wanted.distance_invalid", Assert.Throws<WantedDomainException>(() => Location([], 800)).Code);
    }

    [Fact]
    public void A_single_seeker_sends_no_group_size()
    {
        var filter = JsonDocument.Parse(WantedEvents.For(Post(), removed: false).Payload).RootElement.GetProperty("data").GetProperty("filter");
        Assert.Equal(JsonValueKind.Null, filter.GetProperty("groupSize").ValueKind);
    }

    [Fact]
    public void Paused_removed_and_existing_tenant_ads_are_withdrawn()
    {
        var paused = Post();
        paused.Pause(Now.AddHours(1));
        Assert.Equal(WantedEvents.Withdrawn, WantedEvents.For(paused, removed: false).EventType);

        var removed = Post();
        var message = WantedEvents.For(removed, removed: true);
        Assert.Equal(WantedEvents.Withdrawn, message.EventType);
        Assert.Equal(removed.Version + 1, message.AggregateVersion);

        Assert.Equal(WantedEvents.Withdrawn, WantedEvents.For(Post(WantedKind.ExistingTenantSeeking), removed: false).EventType);
    }
}
