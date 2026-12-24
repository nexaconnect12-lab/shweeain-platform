using Microsoft.EntityFrameworkCore;
using ShweEain.Search.Infrastructure.Persistence;

namespace ShweEain.Search.Infrastructure;

/// <summary>
/// Serialises the writes of one user across Search.Api and Search.Indexer with a transaction-scoped advisory lock
/// (no table privilege needed, so the read-only Search.Api role can take it, K-35). Search.Api takes it before a save
/// that a limit or an account deletion could invalidate; the indexer takes it before it applies an account deletion, so
/// a deletion can never be overtaken by a save that would bring data back. Different users may share a lock slot (hash);
/// that only makes them wait for each other.
/// </summary>
internal static class UserWriteLock
{
    private const int LockClass = 0x5355_5752; // "SUWR": search user writes

    public static Task AcquireAsync(SearchDbContext db, Guid userId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({LockClass}, hashtext({userId.ToString()}))", cancellationToken);
}
