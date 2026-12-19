using Microsoft.EntityFrameworkCore;
using Npgsql;
using ShweEain.Listing.Application;
using ShweEain.Listing.Domain;
using ShweEain.Listing.Infrastructure.Persistence;
using ListingAggregate = ShweEain.Listing.Domain.Listing;

namespace ShweEain.Listing.Infrastructure;

internal sealed class ListingRepository(ListingDbContext db) : IListingRepository
{
    private static readonly ListingState[] Live = [.. ListingAggregate.LiveStates];

    public async Task<Property?> FindPropertyAsync(Guid propertyId, bool lockForUpdate, CancellationToken cancellationToken)
    {
        if (lockForUpdate)
        {
            // INV-06: serialise publishes of one property so the occupancy check sees every committed live offer.
            await db.Database
                .SqlQuery<Guid>($"SELECT id AS \"Value\" FROM listing.property WHERE id = {propertyId} FOR UPDATE")
                .ToListAsync(cancellationToken).ConfigureAwait(false);
        }

        return await db.Properties.FirstOrDefaultAsync(p => p.Id == propertyId, cancellationToken).ConfigureAwait(false);
    }

    public Task<ListingAggregate?> FindListingAsync(Guid listingId, CancellationToken cancellationToken) =>
        db.Listings.FirstOrDefaultAsync(l => l.Id == listingId, cancellationToken);

    public async Task<IReadOnlyList<Occupancy>> OtherLiveOccupanciesAsync(Guid propertyId, Guid exceptListingId, CancellationToken cancellationToken)
    {
        var rows = await db.Listings
            .Where(l => l.PropertyId == propertyId && l.Id != exceptListingId && Live.Contains(l.State))
            .Select(l => new { l.Offer.MaxOccupancy, l.Offer.CurrentOccupants })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. rows.Select(r => new Occupancy(Known.From(r.MaxOccupancy), Known.From(r.CurrentOccupants)))];
    }

    public Task<bool> OtherLiveListingExistsAsync(string offerKey, Guid exceptListingId, CancellationToken cancellationToken) =>
        db.Listings.AnyAsync(l => l.OfferKey == offerKey && l.Id != exceptListingId && Live.Contains(l.State), cancellationToken);

    public Task<bool> RoomInUseAsync(Guid propertyId, Guid roomId, CancellationToken cancellationToken) =>
        db.Listings.AnyAsync(
            l => l.PropertyId == propertyId && l.State != ListingState.Archived && l.State != ListingState.Removed && l.Offer.RoomIds.Contains(roomId),
            cancellationToken);

    public async Task<IReadOnlyList<(Guid ListingId, ListingState State)>> ListByAdvertiserAsync(Guid advertiserId, CancellationToken cancellationToken)
    {
        var rows = await db.Listings.AsNoTracking()
            .Where(l => l.AdvertiserId == advertiserId)
            .OrderBy(l => l.Id)
            .Select(l => new { l.Id, l.State })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. rows.Select(r => (r.Id, r.State))];
    }

    public async Task<IReadOnlyList<Guid>> DueForExpiryAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken) =>
        await db.Listings
            .Where(l => (l.State == ListingState.Active || l.State == ListingState.Paused) && l.ExpiresAt <= now)
            .OrderBy(l => l.ExpiresAt)
            .Select(l => l.Id)
            .Take(limit)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ListingVersion>> ListVersionsAsync(Guid? after, Guid? through, int limit, CancellationToken cancellationToken)
    {
        var start = after ?? Guid.Empty;
        var end = through ?? Guid.AllBitsSet;
        var rows = await db.Database.SqlQuery<VersionRow>($"""
            SELECT id AS "Id", version AS "Version", state AS "State" FROM listing.listing
            WHERE id > {start} AND id <= {end} AND state <> 'draft'
            ORDER BY id LIMIT {limit}
            """).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. rows.Select(r => new ListingVersion(r.Id, r.Version, r.State == "active"))];
    }

    public async Task<ListingVersion?> FindVersionAsync(Guid listingId, CancellationToken cancellationToken)
    {
        var rows = await db.Database.SqlQuery<VersionRow>($"""
            SELECT id AS "Id", version AS "Version", state AS "State" FROM listing.listing WHERE id = {listingId} AND state <> 'draft'
            """).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Count == 0 ? null : new ListingVersion(rows[0].Id, rows[0].Version, rows[0].State == "active");
    }

    private sealed record VersionRow(Guid Id, long Version, string State);

    public Task<ListingDraft?> FindDraftAsync(Guid draftId, CancellationToken cancellationToken) =>
        db.Drafts.FirstOrDefaultAsync(d => d.Id == draftId, cancellationToken);

    public async Task<IReadOnlyList<ListingDraft>> ListDraftsAsync(Guid advertiserId, CancellationToken cancellationToken) =>
        await db.Drafts.AsNoTracking().Where(d => d.AdvertiserId == advertiserId).OrderByDescending(d => d.UpdatedAt).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<int> CountDraftsAsync(Guid advertiserId, CancellationToken cancellationToken) =>
        db.Drafts.CountAsync(d => d.AdvertiserId == advertiserId, cancellationToken);

    public Task<int> DeleteDraftsSavedBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) =>
        db.Drafts.Where(d => d.UpdatedAt < cutoff).ExecuteDeleteAsync(cancellationToken);

    public Task<int> DeleteDraftsOfAsync(Guid advertiserId, CancellationToken cancellationToken) =>
        db.Drafts.Where(d => d.AdvertiserId == advertiserId).ExecuteDeleteAsync(cancellationToken);

    public Task<int> EraseUnitNumbersOfAsync(Guid advertiserId, CancellationToken cancellationToken) =>
        db.Properties.Where(p => p.AdvertiserId == advertiserId && p.UnitNumberProtected != null)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.UnitNumberProtected, (byte[]?)null), cancellationToken);

    public void Add(ListingDraft draft) => db.Drafts.Add(draft);

    public void Remove(ListingDraft draft) => db.Drafts.Remove(draft);

    public async Task<IReadOnlyList<ListingAggregate>> ListPendingReviewAsync(int limit, CancellationToken cancellationToken) =>
        await db.Listings.AsNoTracking().Where(l => l.State == ListingState.PendingReview).OrderBy(l => l.UpdatedAt).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<bool> HasPublishedAsync(Guid advertiserId, CancellationToken cancellationToken) =>
        db.Listings.AnyAsync(l => l.AdvertiserId == advertiserId && l.PublishedAt != null, cancellationToken);

    public Task<bool> SimilarLiveListingOfOthersExistsAsync(Guid advertiserId, string countryCode, string postalCode, Arrangement arrangement, decimal priceAmount, CancellationToken cancellationToken) =>
        db.Listings.AnyAsync(
            l => l.AdvertiserId != advertiserId && l.CountryCode == countryCode && Live.Contains(l.State)
                && l.Offer.Arrangement == arrangement && l.Offer.PriceAmount == priceAmount
                && db.Properties.Any(p => p.Id == l.PropertyId && p.Address.PostalCode == postalCode),
            cancellationToken);

    // photo_ids @> ARRAY[id] can use the GIN index ix_listing_photo_ids; "id = ANY(photo_ids)" cannot.
    public async Task<bool> PhotoIsPublicAsync(Guid photoId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        Guid[] ids = [photoId];
        return await db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (SELECT 1 FROM listing.listing l WHERE l.photo_ids @> {ids} AND l.state = 'active' AND l.expires_at > {now}) AS "Value"
            """).SingleAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> PhotoIsUnderReviewAsync(Guid photoId, CancellationToken cancellationToken)
    {
        Guid[] ids = [photoId];
        return await db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (SELECT 1 FROM listing.listing l WHERE l.photo_ids @> {ids} AND l.state = 'pending_review') AS "Value"
            """).SingleAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlySet<Guid>> PhotosInUseAsync(IReadOnlyCollection<Guid> photoIds, CancellationToken cancellationToken)
    {
        var ids = photoIds.ToArray();
        var rows = await db.Database.SqlQuery<Guid>($"""
            SELECT DISTINCT p AS "Value" FROM listing.listing l, unnest(l.photo_ids) p
            WHERE l.photo_ids && {ids} AND l.state NOT IN ('archived', 'removed') AND p = ANY({ids})
            UNION
            SELECT DISTINCT p FROM listing.listing_draft d, unnest(d.photo_ids) p
            WHERE d.photo_ids && {ids} AND p = ANY({ids})
            """).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.ToHashSet();
    }

    public void Add(Property home) => db.Properties.Add(home);

    public void Add(ListingAggregate listing) => db.Listings.Add(listing);

    public void Remove(ListingAggregate listing) => db.Listings.Remove(listing);

    public void AddOutbox(OutboxMessage message) => db.Outbox.Add(message);
}

/// <summary>
/// One transaction per command (the change tracker is cleared first). The execution strategy does not retry: see
/// <see cref="IListingUnitOfWork"/>.
/// Translates the INV-02 unique index and optimistic-concurrency failures into domain errors.
/// </summary>
internal sealed class ListingUnitOfWork(ListingDbContext db) : IListingUnitOfWork
{
    public async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        var strategy = db.Database.CreateExecutionStrategy();
        try
        {
            return await strategy.ExecuteAsync(
                work,
                static async (context, work, ct) =>
                {
                    var db = (ListingDbContext)context;
                    db.ChangeTracker.Clear();
                    await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
                    var result = await work(ct).ConfigureAwait(false);
                    await db.SaveChangesAsync(ct).ConfigureAwait(false);
                    await transaction.CommitAsync(ct).ConfigureAwait(false);
                    foreach (var entry in db.ChangeTracker.Entries<AggregateRoot>())
                    {
                        entry.Entity.AcceptChanges();
                    }

                    return result;
                },
                verifySucceeded: null,
                cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ListingDomainException("listing.concurrent_change", "The listing was changed by someone else; reload and try again.", [], ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: ListingDbContext.LiveOfferIndex })
        {
            throw new ListingDomainException("listing.offer_already_live", "Another live listing already advertises this offer; repost or edit that one instead.", [], ex);
        }
    }
}
