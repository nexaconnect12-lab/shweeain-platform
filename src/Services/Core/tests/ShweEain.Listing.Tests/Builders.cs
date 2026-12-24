using ShweEain.Listing.Domain;
using ListingAggregate = ShweEain.Listing.Domain.Listing;

namespace ShweEain.Listing.Tests;

/// <summary>Synthetic test data (no real people or addresses).</summary>
internal static class Build
{
    public static readonly DateTimeOffset Now = new(2026, 12, 17, 2, 0, 0, TimeSpan.Zero);
    public static readonly Guid Advertiser = Guid.Parse("00000000-0000-7000-8000-000000000a01");
    public static readonly ListingLifecycleSettings Settings = new(TimeSpan.FromDays(30), TimeSpan.FromHours(24));
    public static readonly AdvertiserStanding Owner = new(AdvertiserType.Owner, false, false, true);

    public static PropertyDetails Details(
        PropertyType type = PropertyType.Condo, FlatType? flat = null, YesNoUnknown ownerStaying = YesNoUnknown.No, int? otherOccupants = 0, decimal? area = 90m) =>
        new(type, flat ?? (type == PropertyType.Hdb ? FlatType.FourRoom : FlatType.NotApplicable), Known.From(area), ownerStaying, Known.From(otherOccupants));

    public static RoomDetails Room(int? maxOccupancy = 2, RoomType type = RoomType.Common) =>
        new(type, BathroomType.Shared, BedType.SuperSingle, Furnishing.Full, Known.From(maxOccupancy));

    public static Property Property(PropertyDetails? details = null, int rooms = 2, int? roomOccupancy = 2)
    {
        var property = Domain.Property.Create(
            Guid.CreateVersion7(Now), Advertiser, "SG", details ?? Details(),
            PropertyAddress.Create("990001", "1", "Synthetic Central Avenue", null), GeoPoint.Create(1.3, 103.85), Now);
        for (var i = 0; i < rooms; i++)
        {
            property.AddRoom(Guid.CreateVersion7(Now), Room(roomOccupancy), Now);
        }

        return property;
    }

    public static Price Price(decimal amount = 900m, PriceBasis basis = PriceBasis.PerRoom) =>
        Domain.Price.Create(Money.Create(amount, "SGD"), basis, PricePeriod.Monthly);

    public static OfferTerms Terms(
        Property property,
        Arrangement arrangement = Arrangement.WholeRoom,
        PriceBasis basis = PriceBasis.PerRoom,
        int? max = 1,
        int? current = 0,
        int? minLease = 6,
        int? maxLease = 12,
        IReadOnlyList<Guid>? rooms = null,
        IReadOnlyList<int>? amenities = null,
        decimal price = 900m) =>
        new(
            arrangement,
            rooms ?? (arrangement == Arrangement.EntireProperty ? [.. property.Rooms.Select(r => r.Id)] : [property.Rooms[0].Id]),
            Price(price, basis),
            DepositTerms.Required(null, 1m),
            AgentFeeTerms.NoFee,
            UtilitiesTerms.Unknown,
            new Occupancy(Known.From(max), Known.From(current)),
            new LeaseTerms(new DateOnly(2027, 1, 1), Known.From(minLease), Known.From(maxLease)),
            HouseRules.Unknown,
            amenities ?? [1, 2]);

    public static ListingAggregate Draft(Property property, OfferTerms? terms = null, bool contact = true)
    {
        var listing = ListingAggregate.CreateDraft(Guid.CreateVersion7(Now), property, terms ?? Terms(property), Now);
        if (contact)
        {
            listing.SetContactChannels([ContactChannel.InAppChat], Now);
        }

        return listing;
    }

    public static ComplianceResult Clean => new([], new HashSet<ReviewReason>());

    public static PublishContext Context(DateTimeOffset? at = null, AdvertiserStanding? advertiser = null, ComplianceResult? compliance = null, bool review = false) =>
        new(at ?? Now, advertiser ?? Owner, Settings, compliance ?? Clean, review);

    public static ListingAggregate Active(Property? property = null)
    {
        property ??= Property();
        var listing = Draft(property);
        listing.Submit(property, Context());
        listing.AcceptChanges();
        return listing;
    }
}
