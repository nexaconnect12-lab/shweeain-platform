using Microsoft.EntityFrameworkCore;
using ShweEain.Search.Application;
using ShweEain.Search.Infrastructure.Persistence;

namespace ShweEain.Search.Infrastructure;

/// <summary>
/// Applies profile events to <c>search.user_block</c> and <c>search.advertiser</c>. Per user, the state row is locked first, so concurrent events of
/// one user apply one at a time and only a newer version wins (the same rule as <c>index_state</c> for listings).
/// </summary>
internal sealed class UserBlockWriter(SearchDbContext db, TimeProvider clock) : IUserBlockWriter
{
    public Task<IndexOutcome> ReplaceBlocksAsync(Guid userId, long version, IReadOnlyCollection<Guid> blockedUserIds, CancellationToken cancellationToken) =>
        InTransactionAsync(userId, version, deleted: false, async ct =>
        {
            await db.Database.ExecuteSqlAsync($"DELETE FROM search.user_block WHERE user_id = {userId}", ct).ConfigureAwait(false);
            if (blockedUserIds.Count > 0)
            {
                var ids = blockedUserIds.ToArray();
                await db.Database.ExecuteSqlAsync(
                    $"INSERT INTO search.user_block (user_id, blocked_advertiser_id) SELECT {userId}, b FROM unnest({ids}) AS b ON CONFLICT DO NOTHING", ct).ConfigureAwait(false);
            }
        }, cancellationToken);

    public Task<IndexOutcome> DeleteUserAsync(Guid userId, long version, CancellationToken cancellationToken) =>
        InTransactionAsync(userId, version, deleted: true, async ct =>
        {
            await db.Database.ExecuteSqlAsync($"DELETE FROM search.user_block WHERE user_id = {userId} OR blocked_advertiser_id = {userId}", ct).ConfigureAwait(false);
            await db.Database.ExecuteSqlAsync($"DELETE FROM search.advertiser WHERE user_id = {userId}", ct).ConfigureAwait(false);
            // Saved rooms, saved searches and alerts of the person (ADR-0016), and their Room Wanted requests (Wanted
            // withdraws them too; the replica forgets the owner at once). Alerts for them are dropped, published or not.
            await db.Database.ExecuteSqlAsync($"DELETE FROM alert.saved_listing WHERE user_id = {userId}", ct).ConfigureAwait(false);
            await db.Database.ExecuteSqlAsync($"DELETE FROM alert.saved_search WHERE user_id = {userId}", ct).ConfigureAwait(false);
            await db.Database.ExecuteSqlAsync($"DELETE FROM alert.alert_delivery WHERE user_id = {userId}", ct).ConfigureAwait(false);
            await db.Database.ExecuteSqlAsync($"DELETE FROM alert.wanted_alert WHERE advertiser_id = {userId}", ct).ConfigureAwait(false);
            await db.Database.ExecuteSqlAsync($"DELETE FROM alert.outbox WHERE payload -> 'data' ->> 'userId' = {userId.ToString()}", ct).ConfigureAwait(false);
            await db.Database.ExecuteSqlAsync($"""
                DELETE FROM alert.wanted_candidate c USING search.wanted_request w WHERE w.request_id = c.request_id AND w.owner_id = {userId}
                """, ct).ConfigureAwait(false);
            await db.Database.ExecuteSqlAsync($"""
                UPDATE search.wanted_request SET active = FALSE, filter = NULL, price_basis = NULL, price_max = NULL, owner_id = '00000000-0000-0000-0000-000000000000'
                WHERE owner_id = {userId}
                """, ct).ConfigureAwait(false);
        }, cancellationToken);

    /// <summary>
    /// Lock order: user state row (tombstone check), advertiser row, then the listing rows, the same order as
    /// <see cref="ListingIndexWriter"/> (advertiser row before its listing row), so the two cannot deadlock and a listing
    /// indexed meanwhile either sees the new values or is updated here.
    /// </summary>
    public async Task<IndexOutcome> ApplyAdvertiserAsync(Guid userId, long version, string advertiserType, IReadOnlyCollection<string> verifiedChannels, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(verifiedChannels);
        string[] channels = [.. verifiedChannels];
        var contactVerified = channels.Length > 0;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        await db.Database.ExecuteSqlAsync(
            $"INSERT INTO search.user_block_state (user_id, last_version, deleted, updated_at) VALUES ({userId}, 0, FALSE, {now}) ON CONFLICT (user_id) DO NOTHING",
            cancellationToken).ConfigureAwait(false);
        var deleted = await db.Database.SqlQuery<bool>(
            $"SELECT deleted AS \"Value\" FROM search.user_block_state WHERE user_id = {userId} FOR SHARE")
            .SingleAsync(cancellationToken).ConfigureAwait(false);
        var applied = !deleted && await db.Database.ExecuteSqlAsync($"""
            INSERT INTO search.advertiser (user_id, advertiser_type, contact_verified, verified_channels, last_version, updated_at)
            VALUES ({userId}, {advertiserType}, {contactVerified}, {channels}, {version}, {now})
            ON CONFLICT (user_id) DO UPDATE SET advertiser_type = EXCLUDED.advertiser_type, contact_verified = EXCLUDED.contact_verified,
                verified_channels = EXCLUDED.verified_channels,
                last_version = EXCLUDED.last_version, updated_at = EXCLUDED.updated_at
            WHERE search.advertiser.last_version < EXCLUDED.last_version
            """, cancellationToken).ConfigureAwait(false) == 1;
        if (!applied)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return IndexOutcome.Stale;
        }

        await db.Database.ExecuteSqlAsync($"""
            UPDATE search.room_listing_index SET advertiser_type = {advertiserType}, contact_verified = contact_channels && {channels}
            WHERE advertiser_id = {userId} AND (advertiser_type <> {advertiserType} OR contact_verified <> (contact_channels && {channels}))
            """, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return IndexOutcome.Applied;
    }

    private async Task<IndexOutcome> InTransactionAsync(Guid userId, long version, bool deleted, Func<CancellationToken, Task> apply, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        if (deleted)
        {
            // Waits for a save of this user in Search.Api that is in progress; saves that start later see the tombstone.
            await UserWriteLock.AcquireAsync(db, userId, cancellationToken).ConfigureAwait(false);
        }

        // Insert-or-lock: the first event of a user creates the row (version 0 is below every real version).
        await db.Database.ExecuteSqlAsync(
            $"INSERT INTO search.user_block_state (user_id, last_version, deleted, updated_at) VALUES ({userId}, 0, FALSE, {now}) ON CONFLICT (user_id) DO NOTHING",
            cancellationToken).ConfigureAwait(false);
        var state = await db.Database.SqlQuery<StateRow>(
            $"SELECT last_version AS \"LastVersion\", deleted AS \"Deleted\" FROM search.user_block_state WHERE user_id = {userId} FOR UPDATE")
            .SingleAsync(cancellationToken).ConfigureAwait(false);
        if (state.Deleted || version <= state.LastVersion)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return IndexOutcome.Stale;
        }

        await apply(cancellationToken).ConfigureAwait(false);
        await db.Database.ExecuteSqlAsync(
            $"UPDATE search.user_block_state SET last_version = {version}, deleted = {deleted}, updated_at = {now} WHERE user_id = {userId}",
            cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return IndexOutcome.Applied;
    }

    private sealed record StateRow(long LastVersion, bool Deleted);
}
