using Microsoft.EntityFrameworkCore;
using ShweEain.Search.Application;
using ShweEain.Search.Infrastructure.Persistence;

namespace ShweEain.Search.Infrastructure;

internal sealed class SearchIndexMaintenance(SearchDbContext db) : ISearchIndexMaintenance
{
    public async Task<IReadOnlyList<IndexStateEntry>> ListIndexStateAsync(Guid? after, int limit, CancellationToken cancellationToken)
    {
        var start = after ?? Guid.Empty;
        var take = Math.Clamp(limit, 1, 10_000);
        var rows = await db.Database.SqlQuery<StateRow>($"""
            SELECT s.listing_id AS "ListingId", s.last_version AS "Version", s.deleted AS "Deleted", r.aggregate_version AS "RowVersion"
            FROM search.index_state s LEFT JOIN search.room_listing_index r ON r.listing_id = s.listing_id
            WHERE s.listing_id > {start} ORDER BY s.listing_id LIMIT {take}
            """).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. rows.Select(r => new IndexStateEntry(r.ListingId, r.Version, r.Deleted, r.RowVersion))];
    }

    public async Task RewindAsync(IReadOnlyCollection<RewindItem> items, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(items);
        foreach (var batch in items.Chunk(1000))
        {
            var ids = batch.Select(i => i.ListingId).ToArray();
            var versions = batch.Select(i => Math.Max(0, i.SourceVersion - 1)).ToArray();
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO search.index_state (listing_id, last_version, deleted, updated_at)
                SELECT id, version, TRUE, now() FROM unnest({ids}, {versions}) AS t(id, version)
                ON CONFLICT (listing_id) DO UPDATE SET last_version = LEAST(search.index_state.last_version, EXCLUDED.last_version), updated_at = now()
                """, cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<bool> RemoveOrphanAsync(IndexStateEntry orphan, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(orphan);
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async ct =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
            await DerivedLocation.LockSharedAsync(db, ct).ConfigureAwait(false);
            var unchanged = await db.Database.SqlQuery<bool>($"""
                SELECT EXISTS (SELECT 1 FROM search.index_state WHERE listing_id = {orphan.ListingId} AND last_version = {orphan.Version} AND NOT deleted FOR UPDATE) AS "Value"
                """).SingleAsync(ct).ConfigureAwait(false);
            if (!unchanged)
            {
                await transaction.CommitAsync(ct).ConfigureAwait(false);
                return false;
            }

            await db.Database.ExecuteSqlAsync($"DELETE FROM search.listing_station_distance WHERE listing_id = {orphan.ListingId}", ct).ConfigureAwait(false);
            await db.Database.ExecuteSqlAsync($"DELETE FROM search.room_listing_index WHERE listing_id = {orphan.ListingId}", ct).ConfigureAwait(false);
            await db.Database.ExecuteSqlAsync($"UPDATE search.index_state SET deleted = TRUE, updated_at = now() WHERE listing_id = {orphan.ListingId}", ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);
    }

    public Task ResetLocationVersionsAsync(CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync("""
            UPDATE search.area SET last_version = 0;
            UPDATE search.transit_line SET last_version = 0;
            UPDATE search.transit_station SET last_version = 0;
            UPDATE search.postal_point SET last_version = 0;
            """, cancellationToken);

    private sealed record StateRow(Guid ListingId, long Version, bool Deleted, long? RowVersion);
}
