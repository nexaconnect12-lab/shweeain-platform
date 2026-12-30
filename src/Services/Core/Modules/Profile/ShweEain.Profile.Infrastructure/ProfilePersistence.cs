using Microsoft.EntityFrameworkCore;
using Npgsql;
using ShweEain.Profile.Application;
using ShweEain.Profile.Domain;
using ShweEain.Profile.Infrastructure.Persistence;

namespace ShweEain.Profile.Infrastructure;

internal sealed class ProfileRepository(ProfileDbContext db) : IProfileRepository, IAdvertiserRepository, IDataLinkRepository
{
    public async Task<UserProfile?> FindAsync(Guid userId, bool lockForUpdate, CancellationToken cancellationToken)
    {
        if (lockForUpdate)
        {
            // The lock is taken by its own statement: EF Core's FromSql does not apply the column names of complex
            // properties (Notifications), so the entity is then loaded normally, inside the same transaction.
            await db.Database.SqlQuery<int>($"SELECT 1 AS \"Value\" FROM profile.user_profile WHERE user_id = {userId} FOR UPDATE")
                .ToListAsync(cancellationToken).ConfigureAwait(false);
        }

        return await db.Profiles.SingleOrDefaultAsync(p => p.UserId == userId, cancellationToken).ConfigureAwait(false);
    }

    public Task<bool> IsDeletedAsync(Guid userId, CancellationToken cancellationToken) =>
        db.DeletedAccounts.AnyAsync(d => d.UserId == userId, cancellationToken);

    public async Task<IReadOnlyList<UserBlock>> ListBlocksAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.Blocks.Where(b => b.UserId == userId).OrderBy(b => b.CreatedAt).ThenBy(b => b.Id).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Guid>> DueForDeletionAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken) =>
        await db.Profiles.AsNoTracking()
            .Where(p => p.DeletionScheduledFor != null && p.DeletionScheduledFor <= now && (p.DeletionRetryAt == null || p.DeletionRetryAt <= now))
            .OrderBy(p => p.DeletionRetryAt ?? p.DeletionScheduledFor)
            .Select(p => p.UserId)
            .Take(limit)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Guid>> PendingListingHideAsync(int limit, CancellationToken cancellationToken) =>
        await db.Profiles.AsNoTracking()
            .Where(p => p.DeletionScheduledFor != null && p.DeletionStartedAt == null && p.DeletionListingsHiddenAt == null)
            .OrderBy(p => p.DeletionRequestedAt)
            .Select(p => p.UserId)
            .Take(limit)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Guid>> ListUserIdsAsync(Guid after, int limit, CancellationToken cancellationToken) =>
        await db.Profiles.AsNoTracking()
            .Where(p => p.UserId.CompareTo(after) > 0)
            .OrderBy(p => p.UserId)
            .Select(p => p.UserId)
            .Take(limit)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(UserProfile profile) => db.Profiles.Add(profile);

    public void Remove(UserProfile profile) => db.Profiles.Remove(profile);

    public void AddBlock(UserBlock block) => db.Blocks.Add(block);

    public void RemoveBlock(UserBlock block) => db.Blocks.Remove(block);

    public Task<int> RemoveBlocksNamingAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Blocks.Where(b => b.BlockedUserId == userId).ExecuteDeleteAsync(cancellationToken);

    public void AddDeleted(DeletedAccount account) => db.DeletedAccounts.Add(account);

    public void AddOutbox(OutboxMessage message) => db.Outbox.Add(message);

    public Task<AdvertiserProfile?> FindAdvertiserAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Advertisers.SingleOrDefaultAsync(a => a.UserId == userId, cancellationToken);

    public async Task<IReadOnlyList<ContactMethod>> ListContactsAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.Contacts.Where(c => c.UserId == userId).OrderBy(c => c.CreatedAt).ThenBy(c => c.Id).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Guid>> FindMessageCheckUsersAsync(string number, DateTimeOffset now, DateTimeOffset confirmedAfter, CancellationToken cancellationToken) =>
        await db.Contacts.AsNoTracking()
            .Where(c => c.Kind == ContactKind.Whatsapp && c.Value == number && (c.CodeExpiresAt > now || c.VerifiedAt > confirmedAfter))
            .OrderByDescending(c => c.CodeSentAt).Select(c => c.UserId).Take(10)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public void AddAdvertiser(AdvertiserProfile advertiser) => db.Advertisers.Add(advertiser);

    public void AddContact(ContactMethod contact) => db.Contacts.Add(contact);

    public void RemoveContact(ContactMethod contact) => db.Contacts.Remove(contact);

    public void AddAcceptance(DeclarationAcceptance acceptance) => db.Acceptances.Add(acceptance);

    public Task<DataLink?> FindLinkAsync(Guid userId, CancellationToken cancellationToken) =>
        db.DataLinks.AsNoTracking().SingleOrDefaultAsync(l => l.UserId == userId, cancellationToken);

    public async Task<DataLink?> FindLinkAsync(byte[] tokenHash, bool lockForUpdate, CancellationToken cancellationToken)
    {
        if (lockForUpdate)
        {
            await db.Database.SqlQuery<int>($"SELECT 1 AS \"Value\" FROM profile.data_link WHERE token_hash = {tokenHash} FOR UPDATE").ToListAsync(cancellationToken).ConfigureAwait(false);
        }

        return await db.DataLinks.SingleOrDefaultAsync(l => l.TokenHash == tokenHash, cancellationToken).ConfigureAwait(false);
    }

    public Task RemoveLinksAsync(Guid userId, DateTimeOffset expiredBefore, CancellationToken cancellationToken) =>
        db.DataLinks.Where(l => l.UserId == userId || l.ExpiresAt <= expiredBefore).ExecuteDeleteAsync(cancellationToken);

    public void AddLink(DataLink link) => db.DataLinks.Add(link);

    public async Task RemoveAdvertiserDataAsync(Guid userId, CancellationToken cancellationToken)
    {
        await db.Contacts.Where(c => c.UserId == userId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        await db.Acceptances.Where(a => a.UserId == userId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        await db.Advertisers.Where(a => a.UserId == userId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class ProfileUnitOfWork(ProfileDbContext db) : IProfileUnitOfWork
{
    public async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        db.ChangeTracker.Clear();
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            var result = await work(cancellationToken).ConfigureAwait(false);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return result;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: ProfileDbContext.ProfileKey or ProfileDbContext.BlockPairIndex or ProfileDbContext.AdvertiserKey or ProfileDbContext.ContactValueIndex })
        {
            throw new ProfileConflictException("A concurrent request changed the same profile.", ex);
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }
}
