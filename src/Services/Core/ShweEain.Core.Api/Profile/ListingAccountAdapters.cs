using ShweEain.Listing.Application;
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
