using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ShweEain.Search.Application;
using ShweEain.Search.Infrastructure.Persistence;

namespace ShweEain.Search.Infrastructure;

/// <summary>
/// Applies Wanted events to <c>search.wanted_request</c> (ADR-0016), one per transaction. The request's row is locked
/// first and only a newer version wins, as for listings. A deleted owner's rows are kept inactive with an empty owner,
/// and a late event for such a request is not applied.
/// </summary>
internal sealed class WantedReplicaWriter(SearchDbContext db, TimeProvider clock) : IWantedReplicaWriter
{
    public async Task<IndexOutcome> UpsertAsync(WantedReplica request, long version, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();

        // The owner's state row first (the order account deletion uses), so a deleted owner's request is never stored.
        await db.Database.ExecuteSqlAsync(
            $"INSERT INTO search.user_block_state (user_id, last_version, deleted, updated_at) VALUES ({request.OwnerId}, 0, FALSE, {now}) ON CONFLICT (user_id) DO NOTHING",
            cancellationToken).ConfigureAwait(false);
        var ownerDeleted = await db.Database.SqlQuery<bool>($"SELECT deleted AS \"Value\" FROM search.user_block_state WHERE user_id = {request.OwnerId} FOR SHARE")
            .SingleAsync(cancellationToken).ConfigureAwait(false);
        var row = await LockAsync(request.RequestId, now, cancellationToken).ConfigureAwait(false);
        if (ownerDeleted || version <= row.LastVersion || (row.LastVersion > 0 && row.OwnerId != request.OwnerId))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return IndexOutcome.Stale;
        }

        // Advertisers are alerted when a request becomes active, and again when it is edited or reposted while active
        // (the filter or the publication time changed); alert.wanted_alert keeps it to one alert per advertiser.
        var filter = JsonSerializer.Serialize(request.Filter, SearchJson.Options);
        var enqueue = !row.Active || row.Filter != filter || request.PublishedAt > row.PublishedAt;
        row.OwnerId = request.OwnerId;
        row.CountryCode = request.CountryCode;
        row.Filter = filter;
        row.PriceBasis = request.PriceBasis;
        row.PriceMax = request.PriceMax;
        row.PublishedAt = request.PublishedAt;
        row.ExpiresAt = request.ExpiresAt;
        row.Active = true;
        row.LastVersion = version;
        row.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        if (enqueue)
        {
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO alert.wanted_candidate (request_id, enqueued_at) VALUES ({request.RequestId}, {now})
                ON CONFLICT (request_id) DO NOTHING
                """, cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return IndexOutcome.Applied;
    }

    public async Task<IndexOutcome> WithdrawAsync(Guid requestId, long version, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        var row = await LockAsync(requestId, now, cancellationToken).ConfigureAwait(false);
        if (version <= row.LastVersion)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return IndexOutcome.Stale;
        }

        row.Active = false;
        row.Filter = null;
        row.PriceBasis = null;
        row.PriceMax = null;
        row.LastVersion = version;
        row.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await db.WantedCandidates.Where(x => x.RequestId == requestId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return IndexOutcome.Applied;
    }

    /// <summary>Insert-or-lock: version 0 and inactive for a request seen for the first time.</summary>
    private async Task<WantedRequestRow> LockAsync(Guid requestId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO search.wanted_request (request_id, owner_id, country_code, active, last_version, updated_at)
            VALUES ({requestId}, '00000000-0000-0000-0000-000000000000', '--', FALSE, 0, {now})
            ON CONFLICT (request_id) DO NOTHING
            """, cancellationToken).ConfigureAwait(false);
        return await db.WantedRequests.FromSql($"SELECT * FROM search.wanted_request WHERE request_id = {requestId} FOR UPDATE")
            .SingleAsync(cancellationToken).ConfigureAwait(false);
    }
}
