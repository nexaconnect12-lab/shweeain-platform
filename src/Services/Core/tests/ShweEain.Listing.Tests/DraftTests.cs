using ShweEain.Listing.Application;
using ShweEain.Listing.Domain;

namespace ShweEain.Listing.Tests;

/// <summary>Wizard drafts (FR-LST-01, FR-LST-02, Phase 13): document shape, content screen and photos.</summary>
public sealed class DraftTests
{
    private const string Full = """
        {
          "countryCode": "SG", "postalCode": "560123", "unitNumber": "05-123a",
          "property": { "propertyType": "hdb", "flatType": "four_room", "floorAreaSqm": 90.5, "ownerStaying": "unknown" },
          "rooms": [ { "roomType": "common", "bathroomType": "shared", "maxOccupancy": 2 }, { "roomType": "master" } ],
          "offer": {
            "arrangement": "whole_room", "roomIndexes": [0], "priceAmount": 850, "priceBasis": "per_room",
            "deposit": { "status": "required", "months": 1 }, "utilities": { "status": "included" },
            "availableFrom": "2027-01-15", "minLeaseMonths": 6, "cooking": "light", "amenityIds": [1, 2]
          },
          "text": { "titleEn": "Common room near Ang Mo Kio MRT" },
          "contactChannels": ["whatsapp", "in_app_chat"],
          "photoIds": ["0194a0f0-0000-7000-8000-000000000001"],
          "step": 4
        }
        """;

    [Fact]
    public void A_full_draft_reads_with_snake_case_values_and_a_normalised_unit_number()
    {
        var doc = DraftDocuments.Parse(Full, 12, out var errors);
        Assert.Empty(errors);
        Assert.NotNull(doc);
        Assert.Equal("#05-123A", doc.UnitNumber);
        Assert.Equal(PropertyType.Hdb, doc.Property!.PropertyType);
        Assert.Equal(FlatType.FourRoom, doc.Property.FlatType);
        Assert.Equal(Arrangement.WholeRoom, doc.Offer!.Arrangement);
        Assert.Equal(new DateOnly(2027, 1, 15), doc.Offer.AvailableFrom);
        Assert.Equal([ContactChannel.Whatsapp, ContactChannel.InAppChat], doc.ContactChannels);

        // Unanswered questions stay absent (null), never zero or false.
        Assert.Null(doc.Rooms![1].BathroomType);
        Assert.Null(doc.Offer.MaxLeaseMonths);
        Assert.Null(doc.Property.OtherOccupants);
    }

    [Fact]
    public void The_stored_document_never_contains_the_unit_number()
    {
        var doc = DraftDocuments.Parse(Full, 12, out _)!;
        var stored = DraftDocuments.Serialize(doc);
        Assert.DoesNotContain("unitNumber", stored, StringComparison.Ordinal);
        Assert.DoesNotContain("05-123", stored, StringComparison.Ordinal);
        Assert.Equal(doc with { UnitNumber = null }, DraftDocuments.Restore(stored) with { Rooms = doc.Rooms, ContactChannels = doc.ContactChannels, PhotoIds = doc.PhotoIds, Offer = doc.Offer });
        Assert.Contains("\"four_room\"", stored, StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_draft_is_valid_because_nothing_is_required_until_publishing()
    {
        Assert.NotNull(DraftDocuments.Parse("{}", 12, out var errors));
        Assert.Empty(errors);
    }

    [Theory]
    [InlineData("""{ "price": 100 }""", "data.price")]
    [InlineData("""{ "offer": { "priceBasis": "per_week" } }""", "data.offer.priceBasis")]
    [InlineData("""{ "offer": { "priceAmount": "850" } }""", "data.offer.priceAmount")]
    [InlineData("""{ "offer": { "arrangement": 1 } }""", "data.offer.arrangement")]
    [InlineData("""{ "property": { "verified": true } }""", "data.property.verified")]
    public void Unknown_members_wrong_types_and_unknown_values_are_refused(string json, string path)
    {
        Assert.Null(DraftDocuments.Parse(json, 12, out var errors));
        Assert.Contains(errors.Keys, k => k.StartsWith(path, StringComparison.Ordinal) || path.StartsWith(k, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("""{ "offer": { "priceAmount": 0 } }""", "data.offer.priceAmount")]
    [InlineData("""{ "offer": { "priceAmount": 850.555 } }""", "data.offer.priceAmount")]
    [InlineData("""{ "offer": { "roomIndexes": [0] } }""", "data.offer.roomIndexes")]
    [InlineData("""{ "rooms": [{}], "offer": { "roomIndexes": [0, 0] } }""", "data.offer.roomIndexes")]
    [InlineData("""{ "unitNumber": "my flat" }""", "data.unitNumber")]
    [InlineData("""{ "postalCode": "56 0123" }""", "data.postalCode")]
    [InlineData("""{ "countryCode": "sg" }""", "data.countryCode")]
    [InlineData("""{ "contactChannels": ["phone", "phone"] }""", "data.contactChannels")]
    [InlineData("""{ "offer": { "minLeaseMonths": 0 } }""", "data.offer.minLeaseMonths")]
    [InlineData("""{ "step": 101 }""", "data.step")]
    public void Values_out_of_range_are_refused_with_the_field_path(string json, string path)
    {
        Assert.Null(DraftDocuments.Parse(json, 12, out var errors));
        Assert.Contains(path, errors.Keys);
    }

    [Fact]
    public void Photos_are_limited_by_configuration_and_must_be_distinct()
    {
        var two = """{ "photoIds": ["0194a0f0-0000-7000-8000-000000000001", "0194a0f0-0000-7000-8000-000000000002"] }""";
        Assert.NotNull(DraftDocuments.Parse(two, 2, out _));
        Assert.Null(DraftDocuments.Parse(two, 1, out var errors));
        Assert.Contains("data.photoIds", errors.Keys);
        Assert.Null(DraftDocuments.Parse("""{ "photoIds": ["0194a0f0-0000-7000-8000-000000000001", "0194a0f0-0000-7000-8000-000000000001"] }""", 5, out _));
    }

    [Fact]
    public void A_title_longer_than_the_listing_limit_is_refused()
    {
        var json = $$"""{ "text": { "titleMy": "{{new string('က', ShweEain.Listing.Domain.Listing.MaxTitleLength + 1)}}" } }""";
        Assert.Null(DraftDocuments.Parse(json, 12, out var errors));
        Assert.Contains("data.text.titleMy", errors.Keys);
    }

    [Theory]
    [InlineData("#05-123", "#05-123")]
    [InlineData("05-123", "#05-123")]
    [InlineData(" #b1-02 ", "#B1-02")]
    [InlineData("#5-1234A", "#5-1234A")]
    [InlineData("level 5", null)]
    [InlineData("#05123", null)]
    [InlineData("", null)]
    public void Unit_numbers_are_normalised(string input, string? expected) =>
        Assert.Equal(expected, DraftDocuments.NormaliseUnitNumber(input));

    [Theory]
    [InlineData("Call 9123 4567 to view", ReviewReason.ContactDetailsInText)]
    [InlineData("+65 8123-4567", ReviewReason.ContactDetailsInText)]
    [InlineData("ဖုန်း ၀၉၁၂၃၄၅၆၇၈၉", ReviewReason.ContactDetailsInText)]
    [InlineData("mail me: owner (at) example.com", ReviewReason.ContactDetailsInText)]
    [InlineData("Telegram @roomowner88", ReviewReason.ContactDetailsInText)]
    [InlineData("whatsapp: +6591234567", ReviewReason.ContactDetailsInText)]
    [InlineData("From 2027-01-15. Call 09 421 234 567", ReviewReason.ContactDetailsInText)]
    [InlineData("See photos at www.example.com/room", ReviewReason.LinkInText)]
    [InlineData("details on https://t.co/x", ReviewReason.LinkInText)]
    [InlineData("Blk 123 #05-123", ReviewReason.UnitNumberInText)]
    [InlineData("unit 12-345, high floor", ReviewReason.UnitNumberInText)]
    public void The_content_screen_flags_contact_details_links_and_unit_numbers(string text, ReviewReason expected) =>
        Assert.Contains(expected, ListingContentScreen.Scan(text));

    [Theory]
    [InlineData("Common room, S$850 a month, 6-12 months lease")]
    [InlineData("Near Ang Mo Kio MRT (NS16), postal 560123, 2 pax")]
    [InlineData("ကျောင်းသားများအတွက် အခန်းငှားမည်။ ရထားဘူတာနှင့် ၅ မိနစ်")]
    [InlineData("Available from 15.01.2027")]
    [InlineData("Available from 2027-01-15, lease to 15-01-2028")]
    [InlineData("လစဉ် 1500000 ကျပ်၊ အာမခံ 2000000 ကျပ်")]
    [InlineData("Rent SGD 12,500,000 is a typo but not a phone number")]
    [InlineData(null)]
    public void Ordinary_listing_text_is_not_flagged(string? text) =>
        Assert.Empty(ListingContentScreen.Scan(text));

    [Fact]
    public void Photos_keep_their_order_and_the_first_is_the_cover()
    {
        var listing = Build.Draft(Build.Property());
        Guid[] photos = [Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7()];
        Assert.True(listing.SetPhotos(photos, Build.Now));
        Assert.Equal(photos, listing.PhotoIds);
        Assert.False(listing.SetPhotos(photos, Build.Now));
        Assert.True(listing.SetPhotos([photos[2], photos[0]], Build.Now));
        Assert.Equal(photos[2], listing.PhotoIds[0]);
    }

    [Fact]
    public void Photos_must_be_distinct_and_within_the_upper_bound()
    {
        var listing = Build.Draft(Build.Property());
        var id = Guid.CreateVersion7();
        Assert.Equal("listing.photos_invalid", Assert.Throws<ListingDomainException>(() => listing.SetPhotos([id, id], Build.Now)).Code);
        Assert.Equal("listing.photos_invalid", Assert.Throws<ListingDomainException>(() => listing.SetPhotos([Guid.Empty], Build.Now)).Code);
        Assert.Equal("listing.photos_invalid", Assert.Throws<ListingDomainException>(() =>
            listing.SetPhotos([.. Enumerable.Range(0, ShweEain.Listing.Domain.Listing.MaxPhotos + 1).Select(_ => Guid.CreateVersion7())], Build.Now)).Code);
    }

    [Fact]
    public void Photos_of_an_active_listing_change_with_a_listing_updated_event_carrying_the_photo_ids()
    {
        var property = Build.Property();
        var listing = Build.Active(property);
        listing.AcceptChanges();
        var photo = Guid.CreateVersion7();
        listing.SetPhotos([photo], Build.Now.AddHours(1));
        Assert.IsType<ListingUpdated>(Assert.Single(listing.DomainEvents));
        Assert.Equal([photo], ListingSnapshot.From(listing, property).PhotoIds);
    }

    [Fact]
    public void A_moderator_takes_out_one_photo_of_a_live_ad_and_the_history_says_so()
    {
        var listing = Build.Active(Build.Property());
        Guid[] photos = [Guid.CreateVersion7(), Guid.CreateVersion7()];
        listing.SetPhotos(photos, Build.Now);
        listing.AcceptChanges();
        listing.RemovePhotoByModerator(photos[0], Build.Now.AddHours(1));
        Assert.Equal([photos[1]], listing.PhotoIds);
        Assert.Equal(ListingState.Active, listing.State);
        Assert.IsType<ListingUpdated>(Assert.Single(listing.DomainEvents));
        Assert.Equal([ListingChange.PhotoRemovedByModerator], listing.History[^1].Changes);
        Assert.Equal("listing.photo_not_found", Assert.Throws<ListingDomainException>(() => listing.RemovePhotoByModerator(photos[0], Build.Now)).Code);

        listing.RemovePhotoByModerator(photos[1], Build.Now.AddHours(2)); // an ad may be without photos
        Assert.Empty(listing.PhotoIds);
        listing.SetPhotos(photos, Build.Now);
        listing.Pause(Build.Now);
        Assert.Equal("listing.invalid_state", Assert.Throws<ListingDomainException>(() => listing.RemovePhotoByModerator(photos[0], Build.Now)).Code);
    }

    [Fact]
    public void A_flagged_draft_goes_to_review_with_its_reasons_recorded()
    {
        var property = Build.Property();
        var listing = Build.Draft(property);
        var flags = new HashSet<ReviewReason> { ReviewReason.ContactDetailsInText, ReviewReason.FirstListing };
        listing.Submit(property, Build.Context(compliance: new ComplianceResult([], flags), review: true));
        Assert.Equal(ListingState.PendingReview, listing.State);
        Assert.Equal([ReviewReason.ContactDetailsInText, ReviewReason.FirstListing], listing.ReviewFlags);
        Assert.Empty(listing.DomainEvents.OfType<ListingPublished>());
    }

    [Fact]
    public void The_unit_number_is_stored_only_in_its_encrypted_form()
    {
        var property = Build.Property();
        property.SetUnitNumber([1, 2, 3], Build.Now);
        Assert.Equal([1, 2, 3], property.UnitNumberProtected);
        property.SetUnitNumber(null, Build.Now);
        Assert.Null(property.UnitNumberProtected);
        Assert.Throws<ArgumentException>(() => property.SetUnitNumber([], Build.Now));
    }
}
