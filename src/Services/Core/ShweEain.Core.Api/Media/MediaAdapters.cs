using ShweEain.Listing.Application;
using ShweEain.Media.Application;
using ShweEain.Profile.Application;

namespace ShweEain.Core.Api.Media;

/// <summary>
/// Listing → Media: which photos an advertiser owns and their content hashes (ADR-0011 pattern). Uses the Media
/// repository port, not <see cref="MediaService"/>, so the two modules' services do not depend on each other in a cycle.
/// </summary>
internal sealed class ListingMediaDirectory(IMediaRepository media) : IListingMediaDirectory
{
    public async Task<IReadOnlyList<ListingPhotoInfo>> FindOwnPhotosAsync(Guid ownerId, IReadOnlyCollection<Guid> photoIds, CancellationToken cancellationToken) =>
        [.. (await media.FindOfOwnerAsync(ownerId, photoIds, cancellationToken).ConfigureAwait(false)).Select(a => new ListingPhotoInfo(a.Id, a.ContentHash))];

    public Task<bool> UploadedByOthersAsync(Guid ownerId, IReadOnlyCollection<string> contentHashes, CancellationToken cancellationToken) =>
        contentHashes.Count == 0 ? Task.FromResult(false) : media.HashUploadedByOthersAsync(ownerId, contentHashes, cancellationToken);
}

/// <summary>Media → Listing: a photo is public while an active listing shows it, and in use while a listing or draft has it.</summary>
internal sealed class ListingMediaUsage(ListingService listings) : IMediaUsage
{
    public Task<bool> IsPublicAsync(Guid assetId, CancellationToken cancellationToken) => listings.IsPhotoPublicAsync(assetId, cancellationToken);

    public Task<bool> IsUnderReviewAsync(Guid assetId, CancellationToken cancellationToken) => listings.IsPhotoUnderReviewAsync(assetId, cancellationToken);

    public Task<IReadOnlySet<Guid>> InUseAsync(IReadOnlyCollection<Guid> assetIds, CancellationToken cancellationToken) => listings.PhotosInUseAsync(assetIds, cancellationToken);
}

/// <summary>Account deletion removes every photo of the user, files included (FR-ACC-05).</summary>
internal sealed class MediaAccountClosure(MediaService media) : IAccountClosureParticipant
{
    public Task OnDeletionRequestedAsync(Guid userId, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task OnAccountDeletingAsync(Guid userId, CancellationToken cancellationToken) => media.DeleteAllOfAsync(userId, cancellationToken);
}
