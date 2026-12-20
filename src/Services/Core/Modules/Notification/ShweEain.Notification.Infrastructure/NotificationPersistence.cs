using Microsoft.EntityFrameworkCore;
using ShweEain.BuildingBlocks.Infrastructure.Persistence;
using ShweEain.Notification.Application;
using ShweEain.Notification.Domain;
using ShweEain.Notification.Infrastructure.Persistence;

namespace ShweEain.Notification.Infrastructure;

internal sealed class NotificationRepository(NotificationDbContext db) : INotificationRepository
{
    /// <summary>INSERT … ON CONFLICT DO NOTHING: a redelivered event (even handled twice at once) adds nothing.</summary>
    public async Task<bool> TryAddAsync(InboxNotification notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);
        var kind = EnumText.ToText(notification.Kind);
        var status = EnumText.ToText(notification.PushStatus);
        return await db.Database.ExecuteSqlAsync($"""
            INSERT INTO notification.notification (id, user_id, kind, source_event_id, data, created_at, read_at, push_status, push_due_at, pushed_at)
            VALUES ({notification.Id}, {notification.UserId}, {kind}, {notification.SourceEventId}, {notification.Data}::jsonb, {notification.CreatedAt}, {notification.ReadAt}, {status}, {notification.PushDueAt}, NULL)
            ON CONFLICT (source_event_id) DO NOTHING
            """, cancellationToken).ConfigureAwait(false) == 1;
    }

    public async Task<IReadOnlyList<InboxNotification>> PageAsync(Guid userId, DateTimeOffset? beforeCreatedAt, Guid? beforeId, int limit, CancellationToken cancellationToken)
    {
        var query = db.Notifications.AsNoTracking().Where(x => x.UserId == userId && x.Kind != NotificationKind.MessageReceived);
        if (beforeCreatedAt is { } at && beforeId is { } id)
        {
            query = query.Where(x => EF.Functions.LessThan(ValueTuple.Create(x.CreatedAt, x.Id), ValueTuple.Create(at, id)));
        }

        return await query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<int> UnreadCountAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Notifications.CountAsync(x => x.UserId == userId && x.ReadAt == null, cancellationToken);

    public Task<InboxNotification?> FindAsync(Guid userId, Guid id, CancellationToken cancellationToken) =>
        db.Notifications.SingleOrDefaultAsync(x => x.Id == id && x.UserId == userId, cancellationToken);

    public Task<int> MarkAllReadAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.Notifications.Where(x => x.UserId == userId && x.ReadAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ReadAt, now), cancellationToken);

    public Task<NotificationPreference?> FindPreferenceAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Preferences.SingleOrDefaultAsync(x => x.UserId == userId, cancellationToken);

    public void AddPreference(NotificationPreference preference) => db.Preferences.Add(preference);

    public Task<PushDevice?> FindDeviceByTokenAsync(string token, CancellationToken cancellationToken) =>
        db.Devices.SingleOrDefaultAsync(x => x.Token == token, cancellationToken);

    public async Task<IReadOnlyList<PushDevice>> DevicesAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.Devices.Where(x => x.UserId == userId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void AddDevice(PushDevice device) => db.Devices.Add(device);

    public void RemoveDevice(PushDevice device) => db.Devices.Remove(device);

    public Task<int> RemoveDevicesAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Devices.Where(x => x.UserId == userId).ExecuteDeleteAsync(cancellationToken);

    public async Task RemoveAllOfAsync(Guid userId, CancellationToken cancellationToken)
    {
        await db.Devices.Where(x => x.UserId == userId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        await db.Preferences.Where(x => x.UserId == userId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        await db.Notifications.Where(x => x.UserId == userId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<InboxNotification>> ClaimDuePushesAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken) =>
        // Marks the rows as taken in this (short) transaction; the sending happens after it commits (ADR-0016).
        await db.Notifications.FromSql($"""
            UPDATE notification.notification SET push_claimed_at = {now}
            WHERE id IN (
                SELECT id FROM notification.notification
                WHERE push_status IN ('pending', 'digest') AND push_due_at <= {now} AND push_claimed_at IS NULL
                ORDER BY push_due_at, id LIMIT {limit} FOR UPDATE SKIP LOCKED)
            RETURNING *
            """).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<int> FailStaleClaimsAsync(DateTimeOffset claimedBefore, CancellationToken cancellationToken) =>
        db.Notifications.Where(x => (x.PushStatus == PushStatus.Pending || x.PushStatus == PushStatus.Digest) && x.PushClaimedAt < claimedBefore)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.PushStatus, PushStatus.Failed).SetProperty(x => x.PushClaimedAt, (DateTimeOffset?)null), cancellationToken);

    public async Task<IReadOnlyList<InboxNotification>> ClaimedAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        await db.Notifications.Where(x => ids.Contains(x.Id) && x.PushClaimedAt != null).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<int> RemoveDevicesByTokenAsync(IReadOnlyCollection<string> tokens, CancellationToken cancellationToken) =>
        db.Devices.Where(x => tokens.Contains(x.Token)).ExecuteDeleteAsync(cancellationToken);

    public Task<int> PushesSentSinceAsync(Guid userId, DateTimeOffset since, CancellationToken cancellationToken) =>
        // One per push: the rows of a digest share one push ID.
        // Chat message pushes are exempt from the daily limit (ADR-0017).
        db.Notifications.Where(x => x.UserId == userId && x.PushStatus == PushStatus.Sent && x.PushedAt >= since && x.Kind != NotificationKind.MessageReceived)
            .Select(x => x.PushId).Distinct().CountAsync(cancellationToken);

    public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) =>
        db.Notifications.Where(x => x.CreatedAt < cutoff).ExecuteDeleteAsync(cancellationToken);
}

internal sealed class NotificationUnitOfWork(NotificationDbContext db) : INotificationUnitOfWork
{
    public async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(
            work,
            static async (context, work, ct) =>
            {
                var db = (NotificationDbContext)context;
                db.ChangeTracker.Clear();
                await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
                var result = await work(ct).ConfigureAwait(false);
                await db.SaveChangesAsync(ct).ConfigureAwait(false);
                await transaction.CommitAsync(ct).ConfigureAwait(false);
                return result;
            },
            verifySucceeded: null,
            cancellationToken).ConfigureAwait(false);
    }
}
