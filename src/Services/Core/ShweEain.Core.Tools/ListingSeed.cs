using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShweEain.Listing.Application;
using ShweEain.Listing.Domain;
using ShweEain.Listing.Infrastructure.Persistence;
using ShweEain.Reference.Application;

namespace ShweEain.Core.Tools;

/// <summary>
/// Synthetic listings for local development (no real people or advertisements, AGREEMENT §28). Uses the synthetic
/// postal codes 990001–990005 of <c>data/seed/location/synthetic-location-v1.json</c> and goes through the Listing
/// application service, so every invariant and the outbox apply. Runs once: if the synthetic advertiser already has
/// properties, nothing is written.
/// </summary>
internal static class ListingSeed
{
    /// <summary>Fixed, obviously synthetic advertiser ID (no Keycloak user exists for it).</summary>
    public static readonly Guid SyntheticAdvertiserId = Guid.Parse("00000000-0000-7000-8000-5ee000000001");

    private static readonly AdvertiserStanding Owner = new(AdvertiserType.Owner, HasCeaNumber: false, IsSuspended: false, DeclarationsAccepted: true);

    private static readonly IReadOnlyCollection<ContactChannel> InApp = [ContactChannel.InAppChat];

    public static async Task<(int Published, bool AlreadySeeded)> RunAsync(IServiceProvider services, DateOnly today, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ListingDbContext>();
        if (await db.Properties.AnyAsync(p => p.AdvertiserId == SyntheticAdvertiserId, cancellationToken).ConfigureAwait(false))
        {
            return (0, true);
        }

        var listings = scope.ServiceProvider.GetRequiredService<ListingService>();
        var amenities = await scope.ServiceProvider.GetRequiredService<IReferenceData>().GetAmenitiesAsync(cancellationToken).ConfigureAwait(false);
        int[] Amenities(params string[] keys) => [.. amenities.Values.Where(a => a.IsActive && keys.Contains(a.Key)).Select(a => a.Id).Order()];

        var from = today.AddDays(14);
        var published = 0;

        // 1. Condo master room, whole room, per room.
        published += await PublishAsync(listings, "990001",
            new PropertyDetails(PropertyType.Condo, FlatType.NotApplicable, Known.Of(95m), YesNoUnknown.No, Known.Of(2)),
            [Room(RoomType.Master, BathroomType.Attached, BedType.Queen, 2), Room(RoomType.Common, BathroomType.Shared, BedType.SuperSingle, 1), Room(RoomType.Common, BathroomType.Shared, BedType.Single, 1)],
            rooms => Offer(Arrangement.WholeRoom, [rooms[0]], 1500m, PriceBasis.PerRoom, new Occupancy(Known.Of(2), Known.Of(0)), Lease(from, 6, 12),
                Amenities("aircon", "wifi", "washing_machine", "swimming_pool", "gym")),
            new ListingText("မာစတာအခန်း ငှားမည်", "Master room with attached bathroom", null, "Synthetic listing for local development."),
            cancellationToken).ConfigureAwait(false);

        // 2. HDB common room, owner staying.
        published += await PublishAsync(listings, "990002",
            new PropertyDetails(PropertyType.Hdb, FlatType.FourRoom, Known.Of(90m), YesNoUnknown.Yes, Known.Of(2)),
            [Room(RoomType.Common, BathroomType.Shared, BedType.SuperSingle, 1), Room(RoomType.Common, BathroomType.Shared, BedType.Single, 1)],
            rooms => Offer(Arrangement.WholeRoom, [rooms[0]], 850m, PriceBasis.PerRoom, new Occupancy(Known.Of(1), Known.Of(0)), Lease(from, 6, null),
                Amenities("ceiling_fan", "wifi", "fridge")),
            new ListingText("ကွန်မွန်အခန်း ငှားမည်", "Common room near the MRT", null, null),
            cancellationToken).ConfigureAwait(false);

        // 3. HDB shared room, per person, one place left.
        published += await PublishAsync(listings, "990003",
            new PropertyDetails(PropertyType.Hdb, FlatType.FiveRoom, Known.Unknown<decimal>(), YesNoUnknown.Yes, Known.Of(3)),
            [Room(RoomType.Common, BathroomType.Shared, BedType.Single, 2)],
            rooms => Offer(Arrangement.SharedRoom, [rooms[0]], 450m, PriceBasis.PerPerson, new Occupancy(Known.Of(2), Known.Of(1)), Lease(from, 6, 12),
                Amenities("aircon", "wifi")),
            new ListingText("အခန်းဖော် ရှာနေသည်", null, null, null),
            cancellationToken).ConfigureAwait(false);

        // 4. Apartment bed space, per bed, unknown lease maximum.
        published += await PublishAsync(listings, "990004",
            new PropertyDetails(PropertyType.Apartment, FlatType.NotApplicable, Known.Unknown<decimal>(), YesNoUnknown.No, Known.Of(0)),
            [Room(RoomType.Common, BathroomType.Shared, BedType.Bunk, 4)],
            rooms => Offer(Arrangement.BedSpace, [rooms[0]], 300m, PriceBasis.PerBed, new Occupancy(Known.Of(4), Known.Of(2)), Lease(from, 1, null),
                Amenities("wifi", "washing_machine")),
            new ListingText(null, "Bed space for working professionals", null, null),
            cancellationToken).ConfigureAwait(false);

        // 5. Condo, entire property, per property.
        published += await PublishAsync(listings, "990005",
            new PropertyDetails(PropertyType.Condo, FlatType.NotApplicable, Known.Of(110m), YesNoUnknown.No, Known.Of(0)),
            [Room(RoomType.Master, BathroomType.Attached, BedType.King, 2), Room(RoomType.Common, BathroomType.Shared, BedType.Queen, 2), Room(RoomType.Study, BathroomType.Unknown, BedType.None, 1)],
            rooms => Offer(Arrangement.EntireProperty, rooms, 4200m, PriceBasis.PerProperty, new Occupancy(Known.Of(5), Known.Of(0)), Lease(from, 12, 24),
                Amenities("aircon", "wifi", "washing_machine", "dryer", "swimming_pool", "gym", "security", "parking")),
            new ListingText(null, "Whole three-bedroom condo unit", null, null),
            cancellationToken).ConfigureAwait(false);

        return (published, false);
    }

    private static async Task<int> PublishAsync(
        ListingService listings, string postalCode, PropertyDetails details, IReadOnlyList<RoomDetails> rooms,
        Func<IReadOnlyList<Guid>, OfferInput> offer, ListingText text, CancellationToken cancellationToken)
    {
        var property = await listings.CreatePropertyAsync(new CreatePropertyCommand(SyntheticAdvertiserId, "SG", postalCode, details, rooms), cancellationToken).ConfigureAwait(false);
        var listingId = await listings.CreateDraftAsync(new CreateDraftCommand(SyntheticAdvertiserId, property.PropertyId, offer(property.RoomIds), text, InApp), cancellationToken).ConfigureAwait(false);
        await listings.SubmitAsync(SyntheticAdvertiserId, listingId, Owner, cancellationToken).ConfigureAwait(false);
        return 1;
    }

    private static RoomDetails Room(RoomType type, BathroomType bathroom, BedType bed, int maxOccupancy) =>
        new(type, bathroom, bed, Furnishing.Full, Known.Of(maxOccupancy));

    private static LeaseTerms Lease(DateOnly from, int min, int? max) => new(from, Known.Of(min), Known.From(max));

    private static OfferInput Offer(Arrangement arrangement, IReadOnlyList<Guid> rooms, decimal price, PriceBasis basis, Occupancy occupancy, LeaseTerms lease, int[] amenityIds) =>
        new(arrangement, rooms, price, "SGD", basis,
            DepositTerms.Required(null, 1m), AgentFeeTerms.NoFee, new UtilitiesTerms(UtilitiesStatus.Included, null),
            occupancy, lease,
            new HouseRules(CookingPolicy.Light, HouseRulePolicy.NotAllowed, HouseRulePolicy.Restricted, HouseRulePolicy.NotAllowed),
            amenityIds);
}
