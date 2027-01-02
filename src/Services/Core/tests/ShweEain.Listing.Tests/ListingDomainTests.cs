using ShweEain.Listing.Domain;
using ListingAggregate = ShweEain.Listing.Domain.Listing;

namespace ShweEain.Listing.Tests;

public sealed class ValueObjectTests
{
    [Fact]
    public void Known_distinguishes_unknown_from_zero()
    {
        Assert.False(Known.From<int>(null).IsKnown);
        Assert.True(Known.Of(0).IsKnown);
        Assert.Throws<InvalidOperationException>(() => _ = Known.Unknown<int>().Value);
        Assert.Null(default(Known<int>).AsNullable());
    }

    [Fact]
    public void Money_rejects_negative_amounts_and_extra_decimals()
    {
        Assert.Throws<ListingDomainException>(() => Money.Create(-1m, "SGD"));
        Assert.Throws<ListingDomainException>(() => Money.Create(1.001m, "SGD"));
        Assert.Throws<ListingDomainException>(() => Money.Create(1m, "sgd!"));
        Assert.Equal(12.5m, Money.Create(12.5m, "SGD").Amount);
    }

    [Fact]
    public void Price_must_be_positive()
    {
        Assert.Equal("listing.price_invalid", Assert.Throws<ListingDomainException>(() => Build.Price(0m)).Code);
    }

    [Fact]
    public void Localized_text_needs_one_language_and_real_Myanmar_script()
    {
        Assert.Equal("listing.title_required", Assert.Throws<ListingDomainException>(() => LocalizedText.Create(" ", null, 10, "title")).Code);
        Assert.Equal("listing.title_my_invalid", Assert.Throws<ListingDomainException>(() => LocalizedText.Create("Room", null, 10, "title")).Code);
        Assert.Equal("listing.title_too_long", Assert.Throws<ListingDomainException>(() => LocalizedText.Create(null, new string('a', 11), 10, "title")).Code);
        Assert.Equal("listing.title_invalid", Assert.Throws<ListingDomainException>(() => LocalizedText.Create(null, "a\u0007b", 10, "title")).Code);
        Assert.Equal("အခန်း", LocalizedText.Create(" အခန်း ", null, 10, "title").My);
    }

    [Theory]
    [InlineData("a\u202Eb")]
    [InlineData("a\u200Bb")]
    [InlineData("\uFEFFab")]
    [InlineData("a\u2066b")] // U+2028 is normalised to a line feed, which is allowed
    public void Localized_text_rejects_invisible_and_bidi_characters(string text)
    {
        Assert.Equal("listing.title_invalid", Assert.Throws<ListingDomainException>(() => LocalizedText.Create(null, text, 20, "title")).Code);
    }

    [Fact]
    public void Localized_text_keeps_zero_width_joiners_used_by_Myanmar()
    {
        Assert.NotNull(LocalizedText.Create("မြန်\u200Cမာ", null, 20, "title").My);
    }

    [Fact]
    public void Occupancy_available_is_unknown_unless_both_values_are_known()
    {
        Assert.Equal(1, new Occupancy(Known.Of(2), Known.Of(1)).Available.Value);
        Assert.False(new Occupancy(Known.Of(2), default).Available.IsKnown);
    }

    [Fact]
    public void Enum_wire_text_is_snake_case()
    {
        Assert.Equal("per_person", WireText.Of(PriceBasis.PerPerson));
        Assert.Equal("pending_review", WireText.Of(ListingState.PendingReview));
        Assert.Equal("whatsapp", WireText.Of(ContactChannel.Whatsapp));
    }
}

public sealed class PropertyTests
{
    [Fact]
    public void Hdb_needs_a_flat_type_and_others_use_not_applicable()
    {
        Assert.Equal("listing.flat_type_invalid", Assert.Throws<ListingDomainException>(() => Build.Property(Build.Details(PropertyType.Hdb, FlatType.NotApplicable))).Code);
        Assert.Equal("listing.flat_type_invalid", Assert.Throws<ListingDomainException>(() => Build.Property(Build.Details(PropertyType.Condo, FlatType.FourRoom))).Code);
        Assert.Equal(FlatType.Unknown, Build.Property(Build.Details(PropertyType.Hdb, FlatType.Unknown)).FlatType);
    }

    [Fact]
    public void Unknown_floor_area_and_occupants_stay_unknown()
    {
        var property = Build.Property(Build.Details(area: null, otherOccupants: null));
        Assert.False(property.FloorAreaSqm.IsKnown);
        Assert.False(property.OtherOccupants.IsKnown);
    }

    [Fact]
    public void Rooms_are_limited_and_unique()
    {
        var property = Build.Property(rooms: 1);
        Assert.Equal("listing.room_id_invalid", Assert.Throws<ListingDomainException>(() => property.AddRoom(property.Rooms[0].Id, Build.Room(), Build.Now)).Code);
        Assert.Equal("listing.room_occupancy_invalid", Assert.Throws<ListingDomainException>(() => property.AddRoom(Guid.NewGuid(), Build.Room(0), Build.Now)).Code);
    }

    [Fact]
    public void Version_increases_once_per_unit_of_work_and_changes_after_creation_raise_property_updated()
    {
        var property = Build.Property();
        Assert.Equal(1, property.Version);
        Assert.Empty(property.DomainEvents);

        property.AcceptChanges();
        Assert.True(property.UpdateDetails(Build.Details(otherOccupants: 3), Build.Now));
        property.AddRoom(Guid.NewGuid(), Build.Room(), Build.Now);

        Assert.Equal(2, property.Version);
        Assert.Single(property.DomainEvents.OfType<PropertyUpdated>());
        Assert.False(property.UpdateDetails(Build.Details(otherOccupants: 3), Build.Now));
    }
}

public sealed class OfferTermsTests
{
    [Fact]
    public void Per_bed_price_only_for_bed_spaces()
    {
        var property = Build.Property();
        Assert.Equal("listing.price_basis_invalid", Assert.Throws<ListingDomainException>(() => Build.Draft(property, Build.Terms(property, basis: PriceBasis.PerBed))).Code);
        Build.Draft(property, Build.Terms(property, Arrangement.BedSpace, PriceBasis.PerBed, max: 2));
    }

    [Fact]
    public void Per_property_price_only_for_an_entire_property()
    {
        var property = Build.Property();
        Assert.Equal("listing.price_basis_invalid", Assert.Throws<ListingDomainException>(() => Build.Draft(property, Build.Terms(property, basis: PriceBasis.PerProperty))).Code);
        Build.Draft(property, Build.Terms(property, Arrangement.EntireProperty, PriceBasis.PerProperty, max: 4));
    }

    [Fact]
    public void Arrangement_decides_how_many_rooms_an_offer_covers()
    {
        var property = Build.Property(rooms: 2);
        var both = property.Rooms.Select(r => r.Id).ToList();
        Assert.Equal("listing.rooms_arrangement_mismatch", Assert.Throws<ListingDomainException>(() => Build.Draft(property, Build.Terms(property, rooms: both))).Code);
        Assert.Equal("listing.rooms_arrangement_mismatch", Assert.Throws<ListingDomainException>(() =>
            Build.Draft(property, Build.Terms(property, Arrangement.EntireProperty, PriceBasis.PerProperty, rooms: [both[0]]))).Code);
        Assert.Equal("listing.room_not_found", Assert.Throws<ListingDomainException>(() => Build.Draft(property, Build.Terms(property, rooms: [Guid.NewGuid()]))).Code);
        Assert.Equal("listing.rooms_required", Assert.Throws<ListingDomainException>(() => Build.Draft(property, Build.Terms(property, rooms: [both[0], both[0]]))).Code);
    }

    [Fact]
    public void Offer_cannot_promise_more_places_than_known_room_capacity()
    {
        var property = Build.Property(roomOccupancy: 2);
        Assert.Equal("listing.occupancy_exceeds_rooms", Assert.Throws<ListingDomainException>(() => Build.Draft(property, Build.Terms(property, max: 3))).Code);

        var unknownRooms = Build.Property(roomOccupancy: null);
        Build.Draft(unknownRooms, Build.Terms(unknownRooms, max: 3));
    }

    [Theory]
    [InlineData(2, 3)]
    [InlineData(null, -1)]
    public void Occupancy_current_must_fit_the_maximum(int? max, int current)
    {
        var property = Build.Property(roomOccupancy: 2);
        Assert.Equal("listing.occupancy_invalid", Assert.Throws<ListingDomainException>(() => Build.Draft(property, Build.Terms(property, max: max, current: current))).Code);
    }

    [Fact]
    public void Lease_minimum_cannot_exceed_maximum_but_either_may_be_unknown()
    {
        var property = Build.Property();
        Assert.Equal("listing.lease_invalid", Assert.Throws<ListingDomainException>(() => Build.Draft(property, Build.Terms(property, minLease: 12, maxLease: 6))).Code);
        Build.Draft(property, Build.Terms(property, minLease: null, maxLease: null));
    }

    [Fact]
    public void Terms_with_inconsistent_amounts_are_rejected()
    {
        var property = Build.Property();
        var terms = Build.Terms(property);
        Assert.Equal("listing.deposit_invalid", Assert.Throws<ListingDomainException>(() => Build.Draft(property, terms with { Deposit = new DepositTerms(TermsStatus.None, 100m, null) })).Code);
        Assert.Equal("listing.deposit_invalid", Assert.Throws<ListingDomainException>(() => Build.Draft(property, terms with { Deposit = DepositTerms.Required(null, null) })).Code);
        Assert.Equal("listing.deposit_invalid", Assert.Throws<ListingDomainException>(() => Build.Draft(property, terms with { Deposit = DepositTerms.Required(null, 1.3m) })).Code);
        Assert.Equal("listing.agent_fee_invalid", Assert.Throws<ListingDomainException>(() => Build.Draft(property, terms with { AgentFee = new AgentFeeTerms(TermsStatus.Required, null) })).Code);
        Assert.Equal("listing.utilities_invalid", Assert.Throws<ListingDomainException>(() => Build.Draft(property, terms with { Utilities = new UtilitiesTerms(UtilitiesStatus.Included, 50m) })).Code);
        Assert.Equal("listing.amenities_invalid", Assert.Throws<ListingDomainException>(() => Build.Draft(property, terms with { AmenityIds = [1, 1] })).Code);
    }

    [Fact]
    public void Offer_key_ignores_room_order_and_depends_on_arrangement()
    {
        var property = Guid.NewGuid();
        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        var key = OfferTerms.OfferKey(property, [a, b], Arrangement.EntireProperty);
        Assert.Equal(key, OfferTerms.OfferKey(property, [b, a], Arrangement.EntireProperty));
        Assert.NotEqual(key, OfferTerms.OfferKey(property, [a, b], Arrangement.WholeRoom));
        Assert.Matches("^[0-9a-f]{64}$", key);
    }
}

public sealed class PublishTests
{
    [Fact]
    public void Submit_publishes_with_validity_from_configuration()
    {
        var property = Build.Property();
        var listing = Build.Draft(property);
        listing.Submit(property, Build.Context());

        Assert.Equal(ListingState.Active, listing.State);
        Assert.Equal(Build.Now, listing.PublishedAt);
        Assert.Equal(Build.Now.AddDays(30), listing.ExpiresAt);
        Assert.Single(listing.Publications);
        Assert.IsType<ListingPublished>(Assert.Single(listing.DomainEvents));
    }

    [Fact]
    public void Inv01_publish_requires_a_contact_channel()
    {
        var property = Build.Property();
        var listing = Build.Draft(property, contact: false);
        var ex = Assert.Throws<ListingDomainException>(() => listing.Submit(property, Build.Context()));
        Assert.Contains(ex.Violations, v => v.Code == "listing.contact_required");
        Assert.Equal(ListingState.Draft, listing.State);
    }

    [Fact]
    public void Inv09_agents_need_a_CEA_number()
    {
        var property = Build.Property();
        var listing = Build.Draft(property);
        var ex = Assert.Throws<ListingDomainException>(() => listing.Submit(property, Build.Context(advertiser: new AdvertiserStanding(AdvertiserType.Agent, false, false, true))));
        Assert.Contains(ex.Violations, v => v.Code == "listing.cea_number_required");

        listing.Submit(property, Build.Context(advertiser: new AdvertiserStanding(AdvertiserType.Agent, true, false, true)));
        Assert.Equal(ListingState.Active, listing.State);
    }

    [Fact]
    public void Inv11_suspended_advertisers_and_missing_declarations_block_publishing()
    {
        var property = Build.Property();
        var listing = Build.Draft(property);
        var ex = Assert.Throws<ListingDomainException>(() => listing.Submit(property, Build.Context(advertiser: new AdvertiserStanding(AdvertiserType.Owner, false, true, false))));
        Assert.Contains(ex.Violations, v => v.Code == "listing.advertiser_suspended");
        Assert.Contains(ex.Violations, v => v.Code == "listing.declarations_required");
    }

    [Fact]
    public void Compliance_violations_block_and_flags_are_recorded()
    {
        var property = Build.Property();
        var blocked = Build.Draft(property);
        var violation = new ComplianceResult([new Violation("listing.occupancy_cap_exceeded", "too many")], new HashSet<ReviewReason>());
        Assert.Contains(Assert.Throws<ListingDomainException>(() => blocked.Submit(property, Build.Context(compliance: violation))).Violations, v => v.Code == "listing.occupancy_cap_exceeded");

        var flagged = Build.Draft(property);
        flagged.Submit(property, Build.Context(compliance: new ComplianceResult([], new HashSet<ReviewReason> { ReviewReason.OccupancyRuleMissing })));
        Assert.Equal([ReviewReason.OccupancyRuleMissing], flagged.ReviewFlags);
    }

    [Fact]
    public void Risky_listings_wait_for_review_and_approval_publishes_them()
    {
        var property = Build.Property();
        var listing = Build.Draft(property);
        listing.Submit(property, Build.Context(review: true));
        Assert.Equal(ListingState.PendingReview, listing.State);
        Assert.Empty(listing.DomainEvents);

        listing.Approve(property, Build.Context(Build.Now.AddHours(1)));
        Assert.Equal(ListingState.Active, listing.State);
        Assert.Equal(Build.Now.AddHours(1).AddDays(30), listing.ExpiresAt);
    }

    [Fact]
    public void Approval_rechecks_standing_and_compliance()
    {
        var property = Build.Property();
        var listing = Build.Draft(property);
        listing.Submit(property, Build.Context(review: true));

        var suspended = Assert.Throws<ListingDomainException>(() => listing.Approve(property, Build.Context(advertiser: new AdvertiserStanding(AdvertiserType.Owner, false, true, true))));
        Assert.Contains(suspended.Violations, v => v.Code == "listing.advertiser_suspended");
        var blocked = new ComplianceResult([new Violation("listing.occupancy_cap_exceeded", "x")], new HashSet<ReviewReason>());
        Assert.Throws<ListingDomainException>(() => listing.Approve(property, Build.Context(compliance: blocked)));
        Assert.Equal(ListingState.PendingReview, listing.State);
    }

    [Fact]
    public void Rejected_listings_stay_rejected_until_resubmitted()
    {
        var property = Build.Property();
        var listing = Build.Draft(property);
        listing.Submit(property, Build.Context(review: true));
        listing.Reject(Build.Now);
        Assert.Equal(ListingState.Rejected, listing.State);
        Assert.Contains(ListingCommand.Resubmit, listing.AllowedCommands(Build.Now, Build.Settings));
    }
}

public sealed class LifecycleTests
{
    [Fact]
    public void Pause_and_resume_keep_the_expiry()
    {
        var property = Build.Property();
        var listing = Build.Active(property);
        listing.Pause(Build.Now.AddDays(1));
        Assert.Equal(ListingState.Paused, listing.State);
        Assert.IsType<ListingPaused>(Assert.Single(listing.DomainEvents));

        listing.Resume(property, Build.Context(Build.Now.AddDays(2)));
        Assert.Equal(ListingState.Active, listing.State);
        Assert.Equal(Build.Now.AddDays(30), listing.ExpiresAt);
    }

    [Fact]
    public void Resume_after_expiry_is_refused()
    {
        var property = Build.Property();
        var listing = Build.Active(property);
        listing.Pause(Build.Now);
        Assert.Equal("listing.expired", Assert.Throws<ListingDomainException>(() => listing.Resume(property, Build.Context(Build.Now.AddDays(31)))).Code);
    }

    [Fact]
    public void Inv05_expires_only_when_due()
    {
        var listing = Build.Active();
        Assert.False(listing.ExpireIfDue(Build.Now.AddDays(29)));
        Assert.True(listing.ExpireIfDue(Build.Now.AddDays(30)));
        Assert.Equal(ListingState.Expired, listing.State);
        Assert.False(listing.ExpireIfDue(Build.Now.AddDays(31)));
    }

    [Fact]
    public void Inv03_repost_applies_confirmed_price_and_records_history()
    {
        var property = Build.Property();
        var listing = Build.Active(property);
        listing.ExpireIfDue(Build.Now.AddDays(30));
        listing.AcceptChanges();
        var at = Build.Now.AddDays(31);

        listing.Repost(property, new RepostConfirmation(Build.Price(950m), new DateOnly(2027, 2, 1)), Build.Context(at));

        Assert.Equal(ListingState.Active, listing.State);
        Assert.Equal(950m, listing.Offer.Price.Money.Amount);
        Assert.Equal(new DateOnly(2027, 2, 1), listing.Offer.Lease.AvailableFrom);
        Assert.Equal(1, listing.RepostCount);
        Assert.Equal(Build.Now, listing.PublishedAt);
        Assert.Equal(at.AddDays(30), listing.ExpiresAt);
        var repost = Assert.Single(listing.Reposts);
        Assert.Equal(ListingState.Expired, repost.FromState);
        Assert.IsType<ListingReposted>(Assert.Single(listing.DomainEvents));
    }

    [Fact]
    public void Inv04_active_listing_repost_needs_the_cooldown()
    {
        var property = Build.Property();
        var listing = Build.Active(property);
        var confirmation = new RepostConfirmation(Build.Price(), new DateOnly(2027, 1, 1));
        Assert.Equal("listing.repost_cooldown", Assert.Throws<ListingDomainException>(() => listing.Repost(property, confirmation, Build.Context(Build.Now.AddHours(23)))).Code);

        listing.Repost(property, confirmation, Build.Context(Build.Now.AddHours(24)));
        Assert.Equal("listing.repost_cooldown", Assert.Throws<ListingDomainException>(() => listing.Repost(property, confirmation, Build.Context(Build.Now.AddHours(30)))).Code);
    }

    [Fact]
    public void Repost_rechecks_rules_against_the_new_terms()
    {
        var property = Build.Property();
        var listing = Build.Active(property);
        listing.MarkRented(Build.Now);
        var blocked = new ComplianceResult([new Violation("listing.min_lease_too_short", "x")], new HashSet<ReviewReason>());
        Assert.Throws<ListingDomainException>(() => listing.Repost(property, new RepostConfirmation(Build.Price(), new DateOnly(2027, 1, 1)), Build.Context(compliance: blocked)));
        Assert.Equal(ListingState.Rented, listing.State);
    }

    [Theory]
    [InlineData(ListingState.Draft)]
    [InlineData(ListingState.Paused)]
    public void Transitions_outside_the_state_machine_are_refused(ListingState state)
    {
        var property = Build.Property();
        var listing = state == ListingState.Draft ? Build.Draft(property) : Build.Active(property);
        if (state == ListingState.Paused)
        {
            listing.Pause(Build.Now);
        }

        Assert.Equal("listing.invalid_state", Assert.Throws<ListingDomainException>(() => listing.Approve(property, Build.Context())).Code);
        Assert.Equal("listing.invalid_state", Assert.Throws<ListingDomainException>(() => listing.Pause(Build.Now)).Code);
    }

    [Fact]
    public void Removed_and_archived_listings_are_final()
    {
        var listing = Build.Active();
        listing.Remove("moderation.spam", Build.Now);
        Assert.Equal(ListingState.Removed, listing.State);
        Assert.Equal("listing.invalid_state", Assert.Throws<ListingDomainException>(() => listing.SetContactChannels([ContactChannel.Phone], Build.Now)).Code);
        Assert.Equal("listing.invalid_state", Assert.Throws<ListingDomainException>(() => listing.Archive(Build.Now)).Code);
    }

    [Fact]
    public void An_accepted_appeal_brings_a_removed_listing_back_hidden_with_its_expiry_date()
    {
        var listing = Build.Active();
        Assert.Equal("listing.invalid_state", Assert.Throws<ListingDomainException>(() => listing.RestoreAfterAppeal(false, Build.Now)).Code);
        listing.Remove("scam", Build.Now);
        var (expiresAt, events) = (listing.ExpiresAt, listing.DomainEvents.Count);
        listing.RestoreAfterAppeal(false, Build.Now.AddDays(3));
        Assert.Equal((ListingState.Paused, expiresAt, (string?)null), (listing.State, listing.ExpiresAt, listing.RemovalReason));
        Assert.Equal(events, listing.DomainEvents.Count); // hidden before and after
        Assert.Equal(ListingAction.Restored, listing.History[^1].Action);

        var ended = Build.Active();
        ended.Remove("scam", Build.Now);
        ended.RestoreAfterAppeal(false, Build.Now.AddDays(30));
        Assert.Equal(ListingState.Expired, ended.State);

        var twin = Build.Active();
        twin.Remove("scam", Build.Now);
        twin.RestoreAfterAppeal(offerIsLive: true, Build.Now);
        Assert.Equal(ListingState.Expired, twin.State);

        var deleted = Build.Active();
        deleted.Remove("scam", Build.Now);
        deleted.DeleteByAdvertiser(Build.Now);
        Assert.Equal("listing.invalid_state", Assert.Throws<ListingDomainException>(() => deleted.RestoreAfterAppeal(false, Build.Now)).Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Called the owner at 9123 4567")]
    [InlineData("SPAM")]
    public void Removal_reason_must_be_a_code(string reason)
    {
        var listing = Build.Active();
        Assert.Equal("listing.removal_reason_required", Assert.Throws<ListingDomainException>(() => listing.Remove(reason, Build.Now)).Code);
    }

    [Fact]
    public void Only_drafts_can_be_deleted()
    {
        var property = Build.Property();
        Build.Draft(property).EnsureDeletable();
        Assert.Throws<ListingDomainException>(() => Build.Active(property).EnsureDeletable());
    }
}

public sealed class EditTests
{
    [Fact]
    public void Inv08_live_price_change_raises_price_changed_with_the_previous_price()
    {
        var property = Build.Property();
        var listing = Build.Active(property);
        listing.ChangeOffer(property, Build.Terms(property, price: 1000m), Build.Clean, Build.Now.AddHours(1), Build.Settings);

        var changed = Assert.IsType<ListingPriceChanged>(Assert.Single(listing.DomainEvents));
        Assert.Equal(900m, changed.PreviousPrice.Money.Amount);
        Assert.Equal(2, listing.Version);
    }

    [Fact]
    public void Inv08_availability_change_and_other_edits_raise_their_own_events()
    {
        var property = Build.Property();
        var listing = Build.Active(property);
        listing.ChangeOffer(property, Build.Terms(property, current: 1), Build.Clean, Build.Now, Build.Settings);
        Assert.IsType<ListingAvailabilityChanged>(Assert.Single(listing.DomainEvents));

        listing.AcceptChanges();
        listing.ChangeOffer(property, Build.Terms(property, current: 1, amenities: [3]), Build.Clean, Build.Now, Build.Settings);
        Assert.IsType<ListingUpdated>(Assert.Single(listing.DomainEvents));

        listing.AcceptChanges();
        listing.ChangeOffer(property, Build.Terms(property, current: 1, amenities: [3]), Build.Clean, Build.Now, Build.Settings);
        Assert.Empty(listing.DomainEvents);
    }

    [Fact]
    public void Inv08_one_commit_raises_one_event_even_when_price_and_availability_change()
    {
        var property = Build.Property();
        var listing = Build.Active(property);
        listing.ChangeOffer(property, Build.Terms(property, price: 1000m, current: 1), Build.Clean, Build.Now, Build.Settings);
        listing.SetText(LocalizedText.Create(null, "Bright room", ListingAggregate.MaxTitleLength, "title"), null, Build.Now);

        var changed = Assert.IsType<ListingPriceChanged>(Assert.Single(listing.DomainEvents));
        Assert.True(changed.AvailabilityChanged);
    }

    [Fact]
    public void The_chat_in_the_app_is_always_offered()
    {
        var listing = Build.Active();
        Assert.True(listing.SetContactChannels([ContactChannel.Viber, ContactChannel.Phone], Build.Now));
        Assert.Equal([ContactChannel.InAppChat, ContactChannel.Phone, ContactChannel.Viber], listing.ContactChannels);
        Assert.True(listing.SetContactChannels([], Build.Now));
        Assert.Equal([ContactChannel.InAppChat], listing.ContactChannels);
        Assert.False(listing.SetContactChannels([ContactChannel.InAppChat], Build.Now));
    }

    [Fact]
    public void Edits_while_paused_raise_no_events()
    {
        var property = Build.Property();
        var listing = Build.Active(property);
        listing.Pause(Build.Now);
        listing.AcceptChanges();
        listing.ChangeOffer(property, Build.Terms(property, price: 1000m), Build.Clean, Build.Now, Build.Settings);
        listing.SetContactChannels([ContactChannel.Phone], Build.Now);
        Assert.Empty(listing.DomainEvents);
        Assert.Equal(1000m, listing.Offer.Price.Money.Amount);
    }

    [Fact]
    public void Live_listing_keeps_its_offer_identity()
    {
        var property = Build.Property();
        var listing = Build.Active(property);
        Assert.Equal("listing.offer_identity_locked", Assert.Throws<ListingDomainException>(() =>
            listing.ChangeOffer(property, Build.Terms(property, rooms: [property.Rooms[1].Id]), Build.Clean, Build.Now, Build.Settings)).Code);
    }

    [Fact]
    public void Live_edits_are_checked_again()
    {
        var property = Build.Property();
        var listing = Build.Active(property);
        var blocked = new ComplianceResult([new Violation("listing.occupancy_cap_exceeded", "x")], new HashSet<ReviewReason>());
        Assert.Throws<ListingDomainException>(() => listing.ChangeOffer(property, Build.Terms(property, max: 2), blocked, Build.Now, Build.Settings));
        Assert.Equal(1, listing.Offer.Occupancy.Max.Value);
    }

    [Fact]
    public void Draft_edits_may_change_rooms_and_raise_no_events()
    {
        var property = Build.Property();
        var listing = Build.Draft(property);
        var key = listing.OfferKey;
        listing.ChangeOffer(property, Build.Terms(property, rooms: [property.Rooms[1].Id]), null, Build.Now, Build.Settings);
        Assert.NotEqual(key, listing.OfferKey);
        Assert.Empty(listing.DomainEvents);
    }

    [Fact]
    public void Text_edits_on_live_listings_raise_listing_updated()
    {
        var property = Build.Property();
        var listing = Build.Active(property);
        Assert.True(listing.SetText(LocalizedText.Create(null, "Bright room", ListingAggregate.MaxTitleLength, "title"), null, Build.Now));
        Assert.IsType<ListingUpdated>(Assert.Single(listing.DomainEvents));
        Assert.Equal("Bright room", listing.Title!.En);
    }
}

public sealed class ComplianceTests
{
    private static readonly ApplicableRules Cap6 = new(Known.Of(6), default);

    [Fact]
    public void Inv06_sum_of_live_offers_and_other_occupants_is_checked_against_the_cap()
    {
        var property = Build.Property(Build.Details(otherOccupants: 2), rooms: 2, roomOccupancy: 3);
        var offer = Build.Terms(property, max: 3);
        var others = new[] { new Occupancy(Known.Of(1), default) };

        Assert.False(ListingCompliance.Evaluate(property, offer, others, Cap6).IsBlocked);
        var over = ListingCompliance.Evaluate(property, offer, [new Occupancy(Known.Of(2), default)], Cap6);
        Assert.Equal("listing.occupancy_cap_exceeded", Assert.Single(over.Violations).Code);
    }

    [Fact]
    public void Inv06_unknown_figures_flag_but_a_known_total_above_the_cap_still_blocks()
    {
        var property = Build.Property(Build.Details(otherOccupants: null), roomOccupancy: 5);
        var result = ListingCompliance.Evaluate(property, Build.Terms(property, max: 2), [], Cap6);
        Assert.False(result.IsBlocked);
        Assert.Contains(ReviewReason.OccupancyUnverified, result.Flags);

        var big = ListingCompliance.Evaluate(property, Build.Terms(property, max: 5), [new Occupancy(Known.Of(2), default)], Cap6);
        Assert.True(big.IsBlocked);
        Assert.Contains("at least", big.Violations[0].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Inv06_no_approved_rule_proceeds_and_flags()
    {
        var property = Build.Property();
        var result = ListingCompliance.Evaluate(property, Build.Terms(property), [], ApplicableRules.None);
        Assert.False(result.IsBlocked);
        Assert.Contains(ReviewReason.OccupancyRuleMissing, result.Flags);
    }

    [Fact]
    public void Inv07_hdb_room_rental_says_whether_the_owner_stays()
    {
        foreach (var staying in new[] { YesNoUnknown.Yes, YesNoUnknown.No, YesNoUnknown.Unknown })
        {
            var property = Build.Property(Build.Details(PropertyType.Hdb, ownerStaying: staying));
            var result = ListingCompliance.Evaluate(property, Build.Terms(property), [], new ApplicableRules(default, Known.Of(6)));
            Assert.Equal(staying == YesNoUnknown.Unknown, result.Violations.Any(v => v.Code == "listing.owner_staying_required"));
        }

        var whole = Build.Property(Build.Details(PropertyType.Hdb, ownerStaying: YesNoUnknown.Unknown));
        var entire = ListingCompliance.Evaluate(whole, Build.Terms(whole, Arrangement.EntireProperty, PriceBasis.PerProperty, max: 4), [], new ApplicableRules(default, Known.Of(6)));
        Assert.DoesNotContain(entire.Violations, v => v.Code == "listing.owner_staying_required");
    }

    [Theory]
    [InlineData(6, false)]
    [InlineData(5, true)]
    [InlineData(null, true)]
    public void Inv07_hdb_minimum_lease_comes_from_rule_data(int? minLease, bool blocked)
    {
        var property = Build.Property(Build.Details(PropertyType.Hdb, ownerStaying: YesNoUnknown.Yes));
        var result = ListingCompliance.Evaluate(property, Build.Terms(property, minLease: minLease), [], new ApplicableRules(default, Known.Of(6)));
        Assert.Equal(blocked, result.Violations.Any(v => v.Code is "listing.min_lease_too_short" or "listing.min_lease_required"));
    }

    [Fact]
    public void Inv07_missing_hdb_lease_rule_flags_instead_of_blocking()
    {
        var property = Build.Property(Build.Details(PropertyType.Hdb, ownerStaying: YesNoUnknown.Yes));
        var result = ListingCompliance.Evaluate(property, Build.Terms(property, minLease: 1), [], ApplicableRules.None);
        Assert.False(result.IsBlocked);
        Assert.Contains(ReviewReason.LeaseRuleMissing, result.Flags);
    }

    [Fact]
    public void Lifecycle_settings_reject_non_positive_validity()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ListingLifecycleSettings(TimeSpan.Zero, TimeSpan.Zero));
    }
}
