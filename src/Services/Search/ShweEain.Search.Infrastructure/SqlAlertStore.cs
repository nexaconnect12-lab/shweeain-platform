using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ShweEain.Search.Application;
using ShweEain.Search.Infrastructure.Persistence;

namespace ShweEain.Search.Infrastructure;

/// <summary>
/// Saved rooms and saved searches in schema <c>alert</c> (ADR-0016). Every write that a limit or a deletion could
/// invalidate first takes the user's write lock (<see cref="UserWriteLock"/>): writes of one user run one at a time (so limits hold), and an account
/// deletion (which takes the same lock) can never be overtaken by a save that would bring data back.
/// </summary>
internal sealed class SqlAlertStore(SearchDbContext db, SqlSearchReadModel readModel, SearchOptions searchOptions) : IAlertStore
{
    public async Task<bool> IsAccountClosedAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.Database.SqlQuery<bool>($"SELECT EXISTS (SELECT 1 FROM search.user_block_state WHERE user_id = {userId} AND deleted) AS \"Value\"")
            .SingleAsync(cancellationToken).ConfigureAwait(false);

    public async Task<bool?> SaveListingAsync(Guid userId, Guid listingId, int limit, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        if (await LockUserAsync(userId, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        if (await db.SavedListings.AnyAsync(x => x.UserId == userId && x.ListingId == listingId, cancellationToken).ConfigureAwait(false))
        {
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }

        if (!await db.Listings.AnyAsync(x => x.ListingId == listingId && x.ExpiresAt > now, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        if (await db.SavedListings.CountAsync(x => x.UserId == userId, cancellationToken).ConfigureAwait(false) >= limit)
        {
            return null;
        }

        db.SavedListings.Add(new SavedListingRow { UserId = userId, ListingId = listingId, SavedAt = now });
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> RemoveListingAsync(Guid userId, Guid listingId, CancellationToken cancellationToken) =>
        await db.SavedListings.Where(x => x.UserId == userId && x.ListingId == listingId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false) > 0;

    public async Task<SavedListingPage> SavedListingsAsync(Guid userId, string? cursor, int pageSize, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // Before any saved row (all saved_at values are far below DateTimeOffset.MaxValue) when there is no cursor.
        var (savedAt, after) = (DateTimeOffset.MaxValue, Guid.Empty);
        if (cursor is not null && !TryReadCursor(cursor, out savedAt, out after))
        {
            throw new FormatException("Invalid cursor.");
        }

        var take = pageSize + 1;
        var rows = await db.Database.SqlQuery<SavedRow>($"""
            SELECT listing_id AS "ListingId", saved_at AS "SavedAt" FROM alert.saved_listing
            WHERE user_id = {userId} AND (saved_at, listing_id) < ({savedAt}, {after})
            ORDER BY saved_at DESC, listing_id DESC LIMIT {take}
            """).ToListAsync(cancellationToken).ConfigureAwait(false);
        var more = rows.Count > pageSize;
        if (more)
        {
            rows.RemoveAt(rows.Count - 1);
        }

        var zone = TimeZoneInfo.FindSystemTimeZoneById(searchOptions.Location.TimeZoneId);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        var items = await readModel.ItemsAsync([.. rows.Select(r => r.ListingId)], now, today, cancellationToken).ConfigureAwait(false);
        var page = rows.Select(r => new SavedListingView(r.ListingId, r.SavedAt, items.GetValueOrDefault(r.ListingId))).ToList();
        return new SavedListingPage(page, more ? WriteCursor(rows[^1].SavedAt, rows[^1].ListingId) : null);
    }

    public async Task<IReadOnlyList<Guid>> SavedListingIdsAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.SavedListings.AsNoTracking().Where(x => x.UserId == userId).OrderByDescending(x => x.SavedAt)
            .Select(x => x.ListingId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<StoredSavedSearch>> SavedSearchesAsync(Guid userId, CancellationToken cancellationToken) =>
        [.. (await db.SavedSearches.AsNoTracking().Where(x => x.UserId == userId).OrderBy(x => x.CreatedAt).ThenBy(x => x.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false)).Select(Stored)];

    public async Task<StoredSavedSearch?> FindSavedSearchAsync(Guid userId, Guid id, CancellationToken cancellationToken) =>
        await db.SavedSearches.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.UserId == userId, cancellationToken).ConfigureAwait(false) is { } row
            ? Stored(row)
            : null;

    public async Task<bool> AddSavedSearchAsync(StoredSavedSearch search, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        if (await LockUserAsync(search.UserId, cancellationToken).ConfigureAwait(false)
            || await db.SavedSearches.CountAsync(x => x.UserId == search.UserId, cancellationToken).ConfigureAwait(false) >= limit)
        {
            return false;
        }

        var row = new SavedSearchRow();
        Copy(search, row);
        db.SavedSearches.Add(row);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> UpdateSavedSearchAsync(StoredSavedSearch search, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        var row = await db.SavedSearches.SingleOrDefaultAsync(x => x.Id == search.Id && x.UserId == search.UserId, cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            return false;
        }

        Copy(search, row);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> RemoveSavedSearchAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var removed = await db.SavedSearches.Where(x => x.Id == id && x.UserId == userId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false) > 0;
        if (removed)
        {
            await db.AlertDeliveries.Where(x => x.SavedSearchId == id).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            // Alerts not yet sent for a search that no longer exists are dropped (the aggregate is the saved search).
            await db.Database.ExecuteSqlAsync($"DELETE FROM alert.outbox WHERE published_at IS NULL AND aggregate_id = {id}", cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return removed;
    }

    /// <summary>
    /// Takes the user's write lock (<see cref="UserWriteLock"/>), then reads the deletion tombstone; true when the
    /// account was deleted. Read after the lock, so a deletion the indexer committed first is always seen, and one it
    /// applies later waits for this transaction and then removes what it saved. Search.Api cannot write the read model
    /// (K-35), so this neither creates nor row-locks <c>search.user_block_state</c>.
    /// </summary>
    private async Task<bool> LockUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        await UserWriteLock.AcquireAsync(db, userId, cancellationToken).ConfigureAwait(false);
        return await db.Database.SqlQuery<bool>($"SELECT EXISTS (SELECT 1 FROM search.user_block_state WHERE user_id = {userId} AND deleted) AS \"Value\"")
            .SingleAsync(cancellationToken).ConfigureAwait(false);
    }

    private sealed record SavedRow(Guid ListingId, DateTimeOffset SavedAt);

    private static StoredSavedSearch Stored(SavedSearchRow r) =>
        new(r.Id, r.UserId, r.Name, r.Filter, r.CountryCode, r.PriceBasis, r.PriceMax, r.PostalLatitude, r.PostalLongitude, r.Frequency, r.AlertsEnabled, r.CreatedAt, r.UpdatedAt);

    private static void Copy(StoredSavedSearch s, SavedSearchRow r)
    {
        r.Id = s.Id;
        r.UserId = s.UserId;
        r.Name = s.Name;
        r.Filter = s.FilterJson;
        r.CountryCode = s.CountryCode;
        r.PriceBasis = s.PriceBasis;
        r.PriceMax = s.PriceMax;
        r.PostalLatitude = s.PostalLatitude;
        r.PostalLongitude = s.PostalLongitude;
        r.Frequency = s.Frequency;
        r.AlertsEnabled = s.AlertsEnabled;
        r.CreatedAt = s.CreatedAt;
        r.UpdatedAt = s.UpdatedAt;
    }

    /// <summary>A plain keyset cursor over the caller's own list (nothing secret in it): saved-at ticks and the listing ID.</summary>
    internal static string WriteCursor(DateTimeOffset savedAt, Guid listingId) =>
        savedAt.UtcTicks.ToString(CultureInfo.InvariantCulture) + "_" + listingId.ToString("N");

    internal static bool TryReadCursor(string cursor, out DateTimeOffset savedAt, out Guid listingId)
    {
        savedAt = default;
        listingId = default;
        var parts = cursor.Split('_');
        if (parts.Length != 2 || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            || ticks < DateTimeOffset.MinValue.UtcTicks || ticks > DateTimeOffset.MaxValue.UtcTicks
            || !Guid.TryParseExact(parts[1], "N", out listingId))
        {
            return false;
        }

        savedAt = new DateTimeOffset(ticks, TimeSpan.Zero);
        return true;
    }
}
