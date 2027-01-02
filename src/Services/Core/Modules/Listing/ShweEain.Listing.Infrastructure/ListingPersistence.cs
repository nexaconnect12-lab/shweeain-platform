using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ShweEain.BuildingBlocks.Infrastructure.Persistence;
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

    private static readonly ListingState[] Ended = [ListingState.Rented, ListingState.Expired, ListingState.Archived, ListingState.Rejected, ListingState.Removed];

    public async Task<IReadOnlyList<Guid>> ListErasableAsync(DateTimeOffset deletedBefore, DateTimeOffset endedBefore, Guid? after, int limit, CancellationToken cancellationToken)
    {
        var query = db.Listings.AsNoTracking().Where(l => Ended.Contains(l.State)
            && (l.OwnerDeletedAt != null || (l.DeletedAt != null && l.UpdatedAt <= deletedBefore) || l.UpdatedAt <= endedBefore));
        if (after is { } id)
        {
            query = query.Where(l => l.Id.CompareTo(id) > 0);
        }

        return await query.OrderBy(l => l.Id).Select(l => l.Id).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    // The history tables are append-only for the runtime role; this function (owner rights) erases ended listings only.
    public async Task<int> EraseListingsAsync(IReadOnlyCollection<Guid> listingIds, DateTimeOffset unchangedSince, CancellationToken cancellationToken)
    {
        var ids = listingIds.ToArray();
        var rows = await db.Database.SqlQuery<int>($"SELECT listing.erase_ended_listings({ids}, {unchangedSince}) AS \"Value\"").ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows[0];
    }

    public Task<int> MarkOwnerDeletedAsync(Guid advertiserId, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.Listings.Where(l => l.AdvertiserId == advertiserId && l.OwnerDeletedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.OwnerDeletedAt, now), cancellationToken);

    public Task<int> DeleteUnusedPropertiesOfAsync(Guid advertiserId, CancellationToken cancellationToken) =>
        db.Properties.Where(p => p.AdvertiserId == advertiserId && !db.Listings.Any(l => l.PropertyId == p.Id)).ExecuteDeleteAsync(cancellationToken);

    public async Task<IReadOnlyList<ClosedListingPhotos>> ClosedListingsWithPhotosAsync(IReadOnlyCollection<Guid> photoIds, CancellationToken cancellationToken)
    {
        var ids = photoIds.ToArray();
        var rows = await db.Database.SqlQuery<ClosedPhotosRow>($"""
            SELECT l.id AS "Id", l.photo_ids AS "PhotoIds" FROM listing.listing l WHERE l.photo_ids && {ids} AND l.state IN ('archived', 'removed')
            """).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. rows.Select(r => new ClosedListingPhotos(r.Id, r.PhotoIds))];
    }

    private sealed record ClosedPhotosRow(Guid Id, Guid[] PhotoIds);

    public void Add(ListingDraft draft) => db.Drafts.Add(draft);

    public void Remove(ListingDraft draft) => db.Drafts.Remove(draft);

    public async Task<IReadOnlyList<ListingAggregate>> ListPendingReviewAsync(int limit, CancellationToken cancellationToken) =>
        await db.Listings.AsNoTracking().Where(l => l.State == ListingState.PendingReview).OrderBy(l => l.UpdatedAt).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<FoundAd>> SearchAsync(AdSearch search, int limit, CancellationToken cancellationToken)
    {
        ListingState[] states = search.State is { } state ? [state] : [ListingState.Active, ListingState.Paused];
        var query = db.Listings.AsNoTracking().Where(l => l.State != ListingState.Draft && l.DeletedAt == null);
        query = search.Id is { } id
            ? query.Where(l => l.Id == id || (l.AdvertiserId == id && states.Contains(l.State)))
            : search.Text is null ? query.Where(l => states.Contains(l.State)) : query;
        if (search.Text is { } text)
        {
            // Like an ID, an ad number finds the ad in any state; the digits may also be in a title.
            var pattern = LikePattern.Containing(text);
            var number = long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
            query = query.Where(l => l.Number == number
                || (states.Contains(l.State) && (EF.Functions.ILike(l.TitleEn!, pattern, LikePattern.Escape) || EF.Functions.ILike(l.TitleMy!, pattern, LikePattern.Escape))));
        }

        if (search.Before is { } before)
        {
            query = query.Where(l => l.Id.CompareTo(before) < 0);
        }

        return await query.OrderByDescending(l => l.Id).Take(limit)
            .Select(l => new FoundAd(l.Id, l.TitleMy, l.TitleEn, l.State, l.AdvertiserId, l.CreatedAt, l.PublishedAt, l.ExpiresAt))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<(IReadOnlyDictionary<DateOnly, int> Published, IReadOnlyDictionary<DateOnly, int> Rented)> CountPerDayAsync(DateTimeOffset start, DateTimeOffset until, string timeZone, CancellationToken cancellationToken)
    {
        var published = await db.Database.SqlQuery<DayCount>($"""
            SELECT (first AT TIME ZONE {timeZone})::date AS "Day", count(*)::integer AS "Count"
            FROM (SELECT min(at) AS first FROM listing.listing_publication GROUP BY listing_id) p
            WHERE first >= {start} AND first < {until} GROUP BY 1
            """).ToDictionaryAsync(d => d.Day, d => d.Count, cancellationToken).ConfigureAwait(false);
        var rented = await db.Database.SqlQuery<DayCount>($"""
            SELECT (at AT TIME ZONE {timeZone})::date AS "Day", count(DISTINCT listing_id)::integer AS "Count"
            FROM listing.listing_history WHERE action = 'marked_rented' AND at >= {start} AND at < {until} GROUP BY 1
            """).ToDictionaryAsync(d => d.Day, d => d.Count, cancellationToken).ConfigureAwait(false);
        return (published, rented);
    }

    private sealed record DayCount(DateOnly Day, int Count);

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

    public async Task<IReadOnlyList<Guid>> DueForExpiryReminderAsync(DateTimeOffset now, TimeSpan window, int limit, CancellationToken cancellationToken)
    {
        var until = now + window;
        return await db.Listings
            .Where(l => (l.State == ListingState.Active || l.State == ListingState.Paused) && l.ExpiryReminderAt == null && l.ExpiresAt > now && l.ExpiresAt <= until)
            .OrderBy(l => l.ExpiresAt)
            .Select(l => l.Id)
            .Take(limit)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Guid>> DueForAvailabilityCheckAsync(
        DateTimeOffset now, AvailabilityCheckSettings check, string timeZone, int limit, CancellationToken cancellationToken)
    {
        // The rule of Listing.AskAvailabilityIfDue, which decides again for each listing.
        var quietSince = now - check.Every;
        var notSince = now - check.NotWithin;
        var endsAfter = now + check.AnswerWithin;
        return await db.Database.SqlQuery<Guid>($"""
            SELECT l.id AS "Value"
            FROM listing.listing l
            JOIN listing.rental_offer o ON o.listing_id = l.id
            CROSS JOIN LATERAL (SELECT coalesce(l.availability_confirmed_at, l.reposted_at, l.published_at) AS at) confirmed
            WHERE l.state = 'active' AND l.availability_asked_at IS NULL AND l.expires_at > {endsAfter}
              AND (confirmed.at <= {quietSince}
                OR (confirmed.at <= {notSince}
                    AND o.available_from <= ({now} AT TIME ZONE {timeZone})::date
                    AND o.available_from > (confirmed.at AT TIME ZONE {timeZone})::date))
            ORDER BY confirmed.at, l.id
            LIMIT {limit}
            """).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Guid>> UnansweredSinceAsync(DateTimeOffset askedBy, DateTimeOffset now, int limit, CancellationToken cancellationToken) =>
        await db.Listings
            .Where(l => l.State == ListingState.Active && l.AvailabilityAskedAt <= askedBy && l.ExpiresAt > now)
            .OrderBy(l => l.AvailabilityAskedAt)
            .Select(l => l.Id)
            .Take(limit)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ListingAggregate>> ListOwnAsync(Guid advertiserId, int limit, CancellationToken cancellationToken) =>
        await db.Listings.AsNoTracking()
            .Where(l => l.AdvertiserId == advertiserId && l.State != ListingState.Draft && l.DeletedAt == null)
            .OrderByDescending(l => l.UpdatedAt).ThenBy(l => l.Id)
            .Take(limit)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ListingHistoryEntry>> ListHistoryAsync(Guid listingId, int limit, CancellationToken cancellationToken) =>
        await db.History.AsNoTracking()
            .Where(h => h.ListingId == listingId)
            .OrderByDescending(h => h.At).ThenByDescending(h => EF.Property<long>(h, ListingDbContext.HistorySequence))
            .Take(limit)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Property>> FindOwnPropertiesAtAsync(Guid advertiserId, string countryCode, string postalCode, CancellationToken cancellationToken) =>
        await db.Properties
            .Where(p => p.AdvertiserId == advertiserId && p.CountryCode == countryCode && p.Address.PostalCode == postalCode)
            .OrderBy(p => p.Id)
            .Take(50)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    /// <summary>Lock class of advertiser locks (the first key of the two-key advisory lock); other uses take other classes.</summary>
    internal const int AdvertiserLockClass = 1401;

    public async Task LockAdvertiserAsync(Guid advertiserId, CancellationToken cancellationToken)
    {
        // A 32-bit digest of the ID: two advertisers sharing one only wait for each other, which is harmless.
        var bytes = advertiserId.ToByteArray();
        var key = BitConverter.ToInt32(bytes, 0) ^ BitConverter.ToInt32(bytes, 4) ^ BitConverter.ToInt32(bytes, 8) ^ BitConverter.ToInt32(bytes, 12);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({AdvertiserLockClass}, {key})", cancellationToken).ConfigureAwait(false);
    }

    public Task<bool> IsActiveAsync(Guid listingId, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.Listings.AnyAsync(l => l.Id == listingId && l.State == ListingState.Active && l.ExpiresAt > now, cancellationToken);

    public async Task<IReadOnlyList<Guid>> ActiveIdsAsync(IReadOnlyCollection<Guid> listingIds, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var ids = listingIds.ToArray();
        return await db.Listings.Where(l => ids.Contains(l.Id) && l.State == ListingState.Active && l.ExpiresAt > now)
            .Select(l => l.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task AddDailyStatsAsync(IReadOnlyCollection<DailyStatDelta> deltas, CancellationToken cancellationToken)
    {
        foreach (var chunk in deltas.Chunk(1000))
        {
            Guid[] ids = [.. chunk.Select(d => d.ListingId)];
            DateOnly[] days = [.. chunk.Select(d => d.Day)];
            int[] views = [.. chunk.Select(d => d.Views)];
            int[] shares = [.. chunk.Select(d => d.Shares)];
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO listing.listing_daily_stat (listing_id, day, views, shares)
                SELECT * FROM unnest({ids}::uuid[], {days}::date[], {views}::integer[], {shares}::integer[])
                ON CONFLICT (listing_id, day) DO UPDATE
                SET views = LEAST(listing_daily_stat.views::bigint + EXCLUDED.views, 2147483647)::integer,
                    shares = LEAST(listing_daily_stat.shares::bigint + EXCLUDED.shares, 2147483647)::integer
                """, cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<IReadOnlyList<DailyStat>> ListDailyStatsAsync(Guid listingId, DateOnly from, CancellationToken cancellationToken) =>
        await db.DailyStats.AsNoTracking()
            .Where(s => s.ListingId == listingId && s.Day >= from)
            .OrderBy(s => s.Day)
            .Select(s => new DailyStat(s.Day, s.Views, s.Shares))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyDictionary<Guid, int>> ViewTotalsAsync(IReadOnlyCollection<Guid> listingIds, DateOnly from, CancellationToken cancellationToken)
    {
        var ids = listingIds.ToArray();
        var rows = await db.DailyStats.AsNoTracking()
            .Where(s => ids.Contains(s.ListingId) && s.Day >= from)
            .GroupBy(s => s.ListingId)
            .Select(g => new { ListingId = g.Key, Views = g.Sum(s => s.Views) })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.ToDictionary(r => r.ListingId, r => r.Views);
    }

    public Task<int> DeleteDailyStatsBeforeAsync(DateOnly cutoff, CancellationToken cancellationToken) =>
        db.DailyStats.Where(s => s.Day < cutoff).ExecuteDeleteAsync(cancellationToken);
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
