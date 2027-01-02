using ShweEain.Listing.Application;
using ShweEain.Location.Application;
using ShweEain.Location.Domain;
using ShweEain.Profile.Application;
using ShweEain.Reference.Application;
using ShweEain.Wanted.Application;
using ShweEain.Wanted.Domain;
using ListingScreen = ShweEain.Listing.Application.ListingContentScreen;
using ListingReason = ShweEain.Listing.Domain.ReviewReason;

namespace ShweEain.Core.Api.Wanted;

// Wanted meets the other modules only through its ports; these adapters translate (ADR-0011 pattern, ADR-0015).

/// <summary>Wanted text is screened by the same rules as listing text (contact details, links, unit numbers, offensive words, names).</summary>
internal sealed class WantedContentScreen(IListingTextScreen screen) : IWantedContentScreen
{
    public IReadOnlySet<WantedReviewReason> Scan(params string?[] texts)
    {
        var reasons = ListingScreen.Scan(texts).Select(Map).OfType<WantedReviewReason>().ToHashSet();
        if (screen.IsOffensive(texts))
        {
            reasons.Add(WantedReviewReason.OffensiveWordInText);
        }

        if (screen.HasName(texts))
        {
            reasons.Add(WantedReviewReason.NameInText);
        }

        return reasons;
    }

    private static WantedReviewReason? Map(ListingReason reason) => reason switch
    {
        ListingReason.ContactDetailsInText => WantedReviewReason.ContactDetailsInText,
        ListingReason.LinkInText => WantedReviewReason.LinkInText,
        ListingReason.UnitNumberInText => WantedReviewReason.UnitNumberInText,
        _ => null,
    };
}

/// <summary>Live listings from Listing (linked listings of existing-tenant ads).</summary>
internal sealed class WantedListingDirectory(ListingService listings) : IWantedListingDirectory
{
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

    public async Task<IReadOnlyList<AreaInfo>> GetAreasAsync(CancellationToken cancellationToken) =>
        [.. (await locations.GetAreasAsync(options.CountryCode, cancellationToken).ConfigureAwait(false))
            .Select(a => new AreaInfo(a.AreaId, a.Name.En, a.Name.My, a.Type is AreaType.Region or AreaType.PlanningArea))];
}

internal sealed class WantedLifestyleCatalog(IReferenceData reference) : IWantedLifestyleCatalog
{
    public async Task<IReadOnlyList<LifestyleItem>> GetAsync(CancellationToken cancellationToken) =>
        [.. (await reference.GetLifestyleOptionsAsync(cancellationToken).ConfigureAwait(false)).Select(o => new LifestyleItem(o.Key, o.Name.En, o.Name.My, o.IsActive))];
}

internal sealed class WantedAmenityCatalog(IReferenceData reference) : IWantedAmenityCatalog
{
    public async Task<IReadOnlySet<int>> ActiveIdsAsync(CancellationToken cancellationToken) =>
        (await reference.GetAmenitiesAsync(cancellationToken).ConfigureAwait(false)).Values.Where(a => a.IsActive).Select(a => a.Id).ToHashSet();
}

/// <summary>Account deletion (FR-ACC-05): requested → the person's ads disappear; deleted → removed for good.</summary>
internal sealed class WantedAccountClosure(WantedService wanted) : IAccountClosureParticipant
{
    public Task OnDeletionRequestedAsync(Guid userId, CancellationToken cancellationToken) => wanted.HideAllOfAsync(userId, cancellationToken);

    public Task OnAccountDeletingAsync(Guid userId, CancellationToken cancellationToken) => wanted.RemoveAllOfAsync(userId, cancellationToken);
}

/// <summary>Profile → Wanted: a person whose account deletion is pending, or who is suspended (Phase 20), shows nothing new (INV-11, as for listings).</summary>
/// <remarks>Uses the Profile repository port, not ProfileService, which depends on Wanted through account closure.</remarks>
internal sealed class WantedMemberDirectory(IProfileRepository profiles) : IWantedMemberDirectory
{
    public async Task<bool> IsClosingAccountAsync(Guid userId, CancellationToken cancellationToken) =>
        await profiles.FindAsync(userId, lockForUpdate: false, cancellationToken).ConfigureAwait(false) is { } profile
        && profile.Restricted;
}
