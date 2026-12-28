using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShweEain.BuildingBlocks.Infrastructure.Messaging;
using ShweEain.Listing.Application;
using ShweEain.Listing.Infrastructure;
using ShweEain.Listing.Infrastructure.Persistence;
using ShweEain.Location.Infrastructure;
using ShweEain.Location.Infrastructure.Persistence;
using ShweEain.Messaging.Infrastructure;
using ShweEain.Messaging.Infrastructure.Persistence;
using ShweEain.Profile.Infrastructure;
using ShweEain.Profile.Infrastructure.Persistence;
using ShweEain.Search.Infrastructure;
using ShweEain.Search.Infrastructure.Persistence;
using ShweEain.Wanted.Infrastructure;
using ShweEain.Wanted.Infrastructure.Persistence;

namespace ShweEain.Core.Tools;

/// <summary>Steps after a restore that need every outbox (NFR-DR-01, ADR-0021, docs/operations/DISASTER_RECOVERY.md).</summary>
public static class RecoveryOperations
{
    /// <summary>Every outbox in the database. A test compares this list with the tables, so a new outbox cannot be forgotten.</summary>
    public static IReadOnlyList<(string Name, OutboxDefinition Definition, Func<IServiceProvider, DbContext> Context)> Outboxes { get; } =
    [
        ("location", LocationModule.Outbox, sp => sp.GetRequiredService<LocationDbContext>()),
        ("profile", ProfileModule.Outbox, sp => sp.GetRequiredService<ProfileDbContext>()),
        ("listing", ListingModule.Outbox, sp => sp.GetRequiredService<ListingDbContext>()),
        ("wanted", WantedModule.Outbox, sp => sp.GetRequiredService<WantedDbContext>()),
        ("messaging", MessagingModule.Outbox, sp => sp.GetRequiredService<MessagingDbContext>()),
        ("alert", SearchModule.AlertOutbox, sp => sp.GetRequiredService<SearchDbContext>()),
    ];

    /// <summary>
    /// Sends the events published since <paramref name="since"/> again. Without this, an event the broker held at the
    /// time of the backup (a scam report on its way to staff, a hidden ad on its way to search) would be lost unnoticed.
    /// </summary>
    public static async Task<IReadOnlyList<(string Name, int Events)>> ReplayAsync(IServiceProvider services, DateTimeOffset since, CancellationToken cancellationToken)
    {
        var result = new List<(string, int)>();
        foreach (var (name, definition, context) in Outboxes)
        {
            result.Add((name, await OutboxMaintenance.ReplayAsync(context(services), definition, since, cancellationToken).ConfigureAwait(false)));
        }

        return result;
    }

    /// <summary>
    /// Tries to decrypt every stored unit number. Only this proves that the key ring, its certificate and its password
    /// belong to the restored database (K-101). No number is returned.
    /// </summary>
    public static async Task<(int Stored, int Unreadable)> VerifyUnitNumbersAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var db = services.GetRequiredService<ListingDbContext>();
        var protector = services.GetRequiredService<IUnitNumberProtector>();
        var (stored, unreadable) = (0, 0);
        foreach (var query in new[] { db.Properties.Select(p => p.UnitNumberProtected), db.Drafts.Select(d => d.UnitNumberProtected) })
        {
            await foreach (var value in query.Where(v => v != null).AsAsyncEnumerable().WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                stored++;
                unreadable += protector.Unprotect(value!) is null ? 1 : 0;
            }
        }

        return (stored, unreadable);
    }
}
