using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NetTopologySuite.Geometries;
using ShweEain.Search.Application;
using ShweEain.Search.Infrastructure.Persistence;

namespace ShweEain.Search.Infrastructure;

/// <summary>
/// Applies one event per transaction. The <c>index_state</c> row is locked first, so the normal and the visibility
/// queue cannot interleave for the same listing; an event whose version is not newer is skipped.
/// </summary>
internal sealed class ListingIndexWriter(SearchDbContext db, TimeProvider clock, IOptions<SearchIndexerOptions> options) : IListingIndexWriter
{
    public Task<IndexOutcome> UpsertAsync(ListingIndexDocument document, long version, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        return ApplyAsync(document.ListingId, version, deleted: false, async () =>
        {
            var row = await db.Listings.FindAsync([document.ListingId], cancellationToken).ConfigureAwait(false);
            if (row is null)
            {
                row = new IndexedListing { ListingId = document.ListingId };
                db.Listings.Add(row);

                // The listing becomes visible (published, reposted, resumed or approved): the alert matcher checks it
                // against saved searches (ADR-0016). Deduplication there makes a repeated candidate harmless.
                await db.Database.ExecuteSqlAsync($"""
                    INSERT INTO alert.listing_candidate (listing_id, enqueued_at) VALUES ({document.ListingId}, {clock.GetUtcNow()})
                    ON CONFLICT (listing_id) DO NOTHING
                    """, cancellationToken).ConfigureAwait(false);
            }

            Copy(document, version, row, clock.GetUtcNow(), options.Value.PublicPointCellMeters);
            await ApplyAdvertiserAsync(row, cancellationToken).ConfigureAwait(false);
        }, cancellationToken);
    }

    public Task<IndexOutcome> RemoveAsync(Guid listingId, long version, CancellationToken cancellationToken) =>
        ApplyAsync(listingId, version, deleted: true, async () =>
            await db.Listings.Where(x => x.ListingId == listingId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false), cancellationToken);

    private async Task<IndexOutcome> ApplyAsync(Guid listingId, long version, bool deleted, Func<Task> change, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var now = clock.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await DerivedLocation.LockSharedAsync(db, cancellationToken).ConfigureAwait(false);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO search.index_state (listing_id, last_version, deleted, updated_at)
            VALUES ({listingId}, 0, FALSE, {now})
            ON CONFLICT (listing_id) DO NOTHING
            """, cancellationToken).ConfigureAwait(false);
        var last = await db.Database
            .SqlQuery<long>($"SELECT last_version AS \"Value\" FROM search.index_state WHERE listing_id = {listingId} FOR UPDATE")
            .SingleAsync(cancellationToken).ConfigureAwait(false);
        if (version <= last)
        {
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return IndexOutcome.Stale;
        }

        await change().ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        if (deleted)
        {
            await DerivedLocation.RemoveListingAsync(db, listingId, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await DerivedLocation.RefreshListingAsync(db, listingId, options.Value.StationDistanceMeters, cancellationToken).ConfigureAwait(false);
        }

        await db.Database.ExecuteSqlAsync($"""
            UPDATE search.index_state SET last_version = {version}, deleted = {deleted}, updated_at = {now}
            WHERE listing_id = {listingId}
            """, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return IndexOutcome.Applied;
    }

    /// <summary>
    /// Takes the advertiser's type and confirmed contacts from the replica (<c>profile.advertiser_changed</c>),
    /// not from the listing event: the listing is "contact verified" when it offers one of those contacts (K-79). The replica row is created as "unknown" when missing and share-locked, so an
    /// advertiser event running at the same time waits for this transaction and then updates this row too.
    /// </summary>
    private async Task ApplyAdvertiserAsync(IndexedListing row, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        // A placeholder until the advertiser's first event arrives, but never for a deleted account (no data kept).
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO search.advertiser (user_id, advertiser_type, contact_verified, last_version, updated_at)
            SELECT {row.AdvertiserId}, 'unknown', FALSE, 0, {now}
            WHERE NOT EXISTS (SELECT 1 FROM search.user_block_state WHERE user_id = {row.AdvertiserId} AND deleted)
            ON CONFLICT (user_id) DO NOTHING
            """, cancellationToken).ConfigureAwait(false);
        var advertiser = await db.Database.SqlQuery<AdvertiserValues>($"""
            SELECT advertiser_type AS "Type", verified_channels AS "Verified" FROM search.advertiser WHERE user_id = {row.AdvertiserId} FOR SHARE
            """).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        row.AdvertiserType = advertiser?.Type ?? "unknown";
        row.ContactVerified = advertiser is not null && row.ContactChannels.Intersect(advertiser.Verified).Any();
    }

    private sealed record AdvertiserValues(string Type, string[] Verified);

    private static void Copy(ListingIndexDocument d, long version, IndexedListing r, DateTimeOffset now, int cellMeters)
    {
        r.AggregateVersion = version;
        r.AdvertiserId = d.AdvertiserId;
        r.CountryCode = d.CountryCode;
        r.Currency = d.Currency;
        // Only the approximate public point is stored (K-33/K-42): never the building point from the snapshot.
        var (latitude, longitude) = PublicPointGrid.Snap(d.Latitude, d.Longitude, cellMeters);
        r.Location = new Point(longitude, latitude) { SRID = 4326 };
        r.PostalCode = d.PostalCode;
        r.PropertyType = d.PropertyType;
        r.FlatType = d.FlatType;
        r.RoomTypes = [.. d.RoomTypes];
        r.Arrangement = d.Arrangement;
        r.BathroomTypes = [.. d.BathroomTypes];
        r.Furnishings = [.. d.Furnishings];
        r.BedTypes = [.. d.BedTypes];
        r.PriceAmount = d.PriceAmount;
        r.PriceBasis = d.PriceBasis;
        r.PricePeriod = d.PricePeriod;
        r.DepositStatus = d.DepositStatus;
        r.DepositAmount = d.DepositAmount;
        r.DepositAmountDerived = d.DepositAmountDerived;
        r.AgentFeeStatus = d.AgentFeeStatus;
        r.AgentFeeAmount = d.AgentFeeAmount;
        r.UtilitiesStatus = d.UtilitiesStatus;
        r.EstMonthlyTotal = d.EstMonthlyTotal;
        r.EstMoveInTotal = d.EstMoveInTotal;
        r.CostEstimateComplete = d.CostEstimateComplete;
        r.MaxOccupancy = Short(d.MaxOccupancy);
        r.CurrentOccupants = Short(d.CurrentOccupants);
        r.AvailableSpaces = Short(d.AvailableSpaces);
        r.CookingPolicy = d.CookingPolicy;
        r.SmokingPolicy = d.SmokingPolicy;
        r.VisitorPolicy = d.VisitorPolicy;
        r.PetPolicy = d.PetPolicy;
        r.OwnerStaying = d.OwnerStaying;
        r.ForGender = d.ForGender;
        r.Couples = d.Couples;
        r.AvailableFrom = d.AvailableFrom;
        r.MinLeaseMonths = Short(d.MinLeaseMonths);
        r.MaxLeaseMonths = Short(d.MaxLeaseMonths);
        r.AmenityIds = [.. d.AmenityIds];
        r.AdvertiserType = d.AdvertiserType;
        r.ContactVerified = d.ContactVerified;
        r.IdentityVerified = d.IdentityVerified;
        r.PhotoCount = checked((short)d.PhotoCount);
        r.CoverPhotoId = d.CoverPhotoId;
        r.PhotoIds = [.. d.PhotoIds ?? []];
        r.ContactChannels = [.. d.ContactChannels ?? []];
        r.CompletenessScore = d.CompletenessScore;
        r.PublishedAt = d.PublishedAt;
        r.ListedAt = d.ListedAt;
        r.UpdatedAt = d.UpdatedAt;
        r.AvailabilityConfirmedAt = d.AvailabilityConfirmedAt;
        r.RepostedAt = d.RepostedAt;
        r.ExpiresAt = d.ExpiresAt;
        r.TitleMy = d.TitleMy;
        r.TitleEn = d.TitleEn;
        r.IndexedAt = now;
    }

    private static short? Short(int? value) => value is { } v ? checked((short)v) : null;
}
