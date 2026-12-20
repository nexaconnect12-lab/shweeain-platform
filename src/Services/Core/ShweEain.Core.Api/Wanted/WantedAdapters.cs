using ShweEain.Listing.Application;
using ShweEain.Location.Application;
using ShweEain.Profile.Application;
using ShweEain.Reference.Application;
using ShweEain.Wanted.Application;
using ShweEain.Wanted.Domain;
using ListingScreen = ShweEain.Listing.Application.ListingContentScreen;
using ListingReason = ShweEain.Listing.Domain.ReviewReason;

namespace ShweEain.Core.Api.Wanted;

// Wanted meets the other modules only through its ports; these adapters translate (ADR-0011 pattern, ADR-0015).

/// <summary>Wanted text is screened by the same rules as listing text (contact details, links, unit numbers).</summary>
internal sealed class WantedContentScreen : IWantedContentScreen
{
    public IReadOnlySet<WantedReviewReason> Scan(params string?[] texts) =>
        ListingScreen.Scan(texts).Select(Map).OfType<WantedReviewReason>().ToHashSet();

    private static WantedReviewReason? Map(ListingReason reason) => reason switch
    {
        ListingReason.ContactDetailsInText => WantedReviewReason.ContactDetailsInText,
        ListingReason.LinkInText => WantedReviewReason.LinkInText,
        ListingReason.UnitNumberInText => WantedReviewReason.UnitNumberInText,
        _ => null,
    };
}

/// <summary>Live listings from Listing, with the stations near them from Location (for matching).</summary>
internal sealed class WantedListingDirectory(ListingService listings, LocationService locations, WantedOptions options) : IWantedListingDirectory
{
    public async Task<ListingFacts?> GetOwnLiveListingAsync(Guid ownerId, Guid listingId, CancellationToken cancellationToken)
    {
        if (await listings.GetOwnLiveSnapshotAsync(ownerId, listingId, cancellationToken).ConfigureAwait(false) is not { } s
            || !Wire.TryParse<PriceBasis>(s.Price.Basis, out var basis)
            || !Wire.TryParse<Arrangement>(s.Arrangement, out var arrangement)
            || !Wire.TryParse<PropertyType>(s.PropertyType, out var propertyType))
        {
            return null;
        }

        var stations = await locations.FindStationsNearAsync(
            s.CountryCode, s.Location.Latitude, s.Location.Longitude, options.MatchStationRadiusMeters, options.MatchStationLimit, cancellationToken).ConfigureAwait(false);
        return new ListingFacts(
            s.ListingId,
            s.CountryCode,
            s.Price.Amount,
            s.Price.Currency,
            basis,
            arrangement,
            [.. s.Rooms.Select(r => Wire.TryParse<RoomType>(r.RoomType, out var t) ? (RoomType?)t : null).OfType<RoomType>()],
            propertyType,
            Wire.TryParse<Cooking>(s.CookingPolicy, out var cooking) ? cooking : null,
            Wire.TryParse<DepositTerms>(s.DepositStatus, out var deposit) ? deposit : DepositTerms.Unknown,
            s.DepositAmount,
            s.DepositMonths,
            s.AvailableSpaces,
            s.MaxOccupancy,
            s.AvailableFrom,
            s.MinLeaseMonths,
            s.MaxLeaseMonths,
            [.. stations.Select(n => new StationDistance(n.StationId, [.. n.Lines.Select(l => l.LineCode)], n.DistanceMeters))]);
    }

    public Task<bool> IsOwnLiveListingAsync(Guid ownerId, Guid listingId, CancellationToken cancellationToken) =>
        listings.IsOwnLiveListingAsync(ownerId, listingId, cancellationToken);

    public Task<IReadOnlySet<Guid>> LiveListingIdsAsync(IReadOnlyCollection<Guid> listingIds, CancellationToken cancellationToken) =>
        listings.LiveListingIdsAsync(listingIds, cancellationToken);
}

internal sealed class WantedLocationDirectory(LocationService locations, WantedOptions options) : IWantedLocationDirectory
{
    public async Task<IReadOnlyList<StationInfo>> GetOpenStationsAsync(IReadOnlyCollection<int> stationIds, CancellationToken cancellationToken) =>
        [.. (await locations.GetOpenStationsAsync(options.CountryCode, stationIds, cancellationToken).ConfigureAwait(false))
            .Select(s => new StationInfo(s.StationId, s.Name.En, s.Name.My, [.. s.Lines.Select(l => l.LineCode)]))];

    public async Task<IReadOnlySet<string>> GetLineCodesAsync(CancellationToken cancellationToken) =>
        (await locations.GetLineCodesAsync(options.CountryCode, cancellationToken).ConfigureAwait(false)).ToHashSet(StringComparer.Ordinal);
}

internal sealed class WantedLifestyleCatalog(IReferenceData reference) : IWantedLifestyleCatalog
{
    public async Task<IReadOnlyList<LifestyleItem>> GetAsync(CancellationToken cancellationToken) =>
        [.. (await reference.GetLifestyleOptionsAsync(cancellationToken).ConfigureAwait(false)).Select(o => new LifestyleItem(o.Key, o.Name.En, o.Name.My, o.IsActive))];
}

/// <summary>Account deletion (FR-ACC-05): requested → the person's ads disappear; deleted → removed for good.</summary>
internal sealed class WantedAccountClosure(WantedService wanted) : IAccountClosureParticipant
{
    public Task OnDeletionRequestedAsync(Guid userId, CancellationToken cancellationToken) => wanted.HideAllOfAsync(userId, cancellationToken);

    public Task OnAccountDeletingAsync(Guid userId, CancellationToken cancellationToken) => wanted.RemoveAllOfAsync(userId, cancellationToken);
}

/// <summary>Profile → Wanted: a person whose account deletion is pending shows nothing new (INV-11, as for listings).</summary>
/// <remarks>Uses the Profile repository port, not ProfileService, which depends on Wanted through account closure.</remarks>
internal sealed class WantedMemberDirectory(IProfileRepository profiles) : IWantedMemberDirectory
{
    public async Task<bool> IsClosingAccountAsync(Guid userId, CancellationToken cancellationToken) =>
        await profiles.FindAsync(userId, lockForUpdate: false, cancellationToken).ConfigureAwait(false) is { } profile
        && profile.DeletionPending;
}
