using ShweEain.BuildingBlocks.Infrastructure.Persistence;
using ShweEain.Listing.Application;
using ShweEain.Listing.Domain;
using ShweEain.Profile.Application;

namespace ShweEain.Core.Api.Profile;

/// <summary>Profile → Listing module API, wired in-process by Core.Api (ADR-0011, BOUNDED_CONTEXTS.md §4 rule 3).</summary>
internal sealed class ListingAdvertiserLookup(ListingService listings) : IListingAdvertiserLookup
{
    public Task<Guid?> FindAdvertiserAsync(Guid listingId, CancellationToken cancellationToken) =>
        listings.FindPublishedAdvertiserAsync(listingId, cancellationToken);
}

/// <summary>The Listing module's part in closing an account: hide on request, close everything on deletion.</summary>
internal sealed class ListingAccountClosure(ListingService listings) : IAccountClosureParticipant
{
    public Task OnDeletionRequestedAsync(Guid userId, CancellationToken cancellationToken) =>
        listings.WithdrawAdvertiserAsync(userId, cancellationToken);

    public Task OnAccountDeletingAsync(Guid userId, CancellationToken cancellationToken) =>
        listings.CloseAdvertiserAsync(userId, cancellationToken);
}

/// <summary>
/// Listing → Profile: advertiser standing and public advertiser details (Phase 12, ADR-0011). A user who is closing
/// the account counts as suspended (INV-11), so nothing new is published while deletion is pending.
/// </summary>
internal sealed class ProfileAdvertiserDirectory(AdvertiserService advertisers) : IAdvertiserDirectory
{
    public async Task<AdvertiserStanding?> GetStandingAsync(Guid advertiserId, CancellationToken cancellationToken) =>
        await advertisers.GetStandingAsync(advertiserId, cancellationToken).ConfigureAwait(false) is { } s
            ? new AdvertiserStanding(Map(s.Kind), s.HasCeaNumber, IsSuspended: s.AccountClosing, s.DeclarationsAccepted)
            : null;

    public async Task<PublicAdvertiserInfo?> FindPublicAsync(Guid advertiserId, IReadOnlyCollection<string> offeredChannels, CancellationToken cancellationToken) =>
        await advertisers.GetPublicAsync(advertiserId, cancellationToken).ConfigureAwait(false) is { } p
            ? new PublicAdvertiserInfo(Map(p.Kind), p.CeaNumber, [.. p.VisibleContacts.Select(EnumText.ToText).Where(offeredChannels.Contains)])
            : null;

    internal static AdvertiserType Map(ShweEain.Profile.Domain.AdvertiserKind kind) => kind switch
    {
        ShweEain.Profile.Domain.AdvertiserKind.Owner => AdvertiserType.Owner,
        ShweEain.Profile.Domain.AdvertiserKind.AuthorisedTenant => AdvertiserType.AuthorisedTenant,
        ShweEain.Profile.Domain.AdvertiserKind.Agent => AdvertiserType.Agent,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
