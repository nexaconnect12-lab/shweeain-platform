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
