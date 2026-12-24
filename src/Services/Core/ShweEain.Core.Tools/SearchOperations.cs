using Microsoft.Extensions.DependencyInjection;
using ShweEain.Listing.Application;
using ShweEain.Location.Application;
using ShweEain.Search.Application;

namespace ShweEain.Core.Tools;

/// <summary>
/// Search reconciliation and rebuild (DOMAIN_EVENTS.md §7). An ops tool may read both the Listing module and the search
/// schema (it runs as the migrator). Repairs go through events (the Listing outbox); the tool writes to the search schema
/// only to rewind a recorded version (so a republished event applies) and to hide orphan rows that have no source.
/// </summary>
public static class SearchOperations
{
    private const int PageSize = 5000;

    /// <summary>
    /// Compares the source with the index in ID windows: each window's index page is read <em>before</em> the source rows
    /// of the same ID range, so a listing published during the run can only look "behind" (harmless), never like an
    /// orphan or "ahead". Memory stays at one page per side.
    /// </summary>
    public static async Task<ReconciliationPlan> PlanAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        await using var scope = services.CreateAsyncScope();
        var listings = scope.ServiceProvider.GetRequiredService<ListingService>();
        var maintenance = scope.ServiceProvider.GetRequiredService<ISearchIndexMaintenance>();
        var builder = new ReconciliationPlanner.Builder();
        Guid? after = null;
        while (true)
        {
            var index = await maintenance.ListIndexStateAsync(after, PageSize, cancellationToken).ConfigureAwait(false);
            var last = index.Count < PageSize;
            Guid? through = last ? null : index[^1].ListingId;
            var window = index.ToDictionary(e => e.ListingId);
            var sourceAfter = after;
            while (true)
            {
                var source = await listings.ListVersionsAsync(sourceAfter, through, PageSize, cancellationToken).ConfigureAwait(false);
                foreach (var s in source)
                {
                    builder.Add(new SourceListingVersion(s.ListingId, s.Version, s.Visible), window.Remove(s.ListingId, out var e) ? e : null);
                }

                if (source.Count < PageSize)
                {
                    break;
                }

                sourceAfter = source[^1].ListingId;
            }

            foreach (var e in window.Values)
            {
                builder.Add(null, e);
            }

            if (last)
            {
                return builder.Build();
            }

            after = through;
        }
    }

    /// <summary>
    /// Compares and, with <paramref name="fix"/>, repairs: republishes listings the index is behind on, rewinds then
    /// republishes the ones in a different state at the same or a newer version, and hides orphan rows after checking
    /// once more that their listing does not exist.
    /// </summary>
    public static async Task<ReconciliationResult> ReconcileAsync(IServiceProvider services, bool fix, CancellationToken cancellationToken)
    {
        var plan = await PlanAsync(services, cancellationToken).ConfigureAwait(false);
        if (!fix)
        {
            return new ReconciliationResult(plan, new RepublishResult(0, 0), 0);
        }

        await using var scope = services.CreateAsyncScope();
        var listings = scope.ServiceProvider.GetRequiredService<ListingService>();
        var maintenance = scope.ServiceProvider.GetRequiredService<ISearchIndexMaintenance>();
        // Rewind first: a republished event that reached the indexer before the rewind would be skipped as stale.
        await maintenance.RewindAsync(plan.Rewind, cancellationToken).ConfigureAwait(false);
        var republished = await listings.RepublishAsync([.. plan.Republish, .. plan.Rewind.Select(r => r.ListingId)], cancellationToken).ConfigureAwait(false);
        var hidden = await HideOrphansAsync(listings, maintenance, plan.Orphans, cancellationToken).ConfigureAwait(false);
        return new ReconciliationResult(plan, republished, hidden);
    }

    /// <summary>
    /// Rebuilds the read model in place, without emptying it (search keeps serving the current rows): location records
    /// are republished after their replica versions are reset, every non-draft listing is rewound and republished
    /// (snapshots for active ones, hidden events for the rest, which also keeps their tombstones), and orphan rows are
    /// hidden. Every row is rewritten and every distance recomputed as the indexer works through the events.
    /// </summary>
    public static async Task<RebuildResult> RebuildAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        await using var scope = services.CreateAsyncScope();
        var maintenance = scope.ServiceProvider.GetRequiredService<ISearchIndexMaintenance>();
        var listings = scope.ServiceProvider.GetRequiredService<ListingService>();
        await maintenance.ResetLocationVersionsAsync(cancellationToken).ConfigureAwait(false);
        var location = await scope.ServiceProvider.GetRequiredService<ILocationEventPublisher>().RepublishAllAsync(cancellationToken).ConfigureAwait(false);

        var (written, skipped) = (0, 0);
        Guid? after = null;
        while (true)
        {
            var page = await listings.ListVersionsAsync(after, null, PageSize, cancellationToken).ConfigureAwait(false);
            await maintenance.RewindAsync([.. page.Select(v => new RewindItem(v.ListingId, v.Version))], cancellationToken).ConfigureAwait(false);
            var result = await listings.RepublishAsync([.. page.Select(v => v.ListingId)], cancellationToken).ConfigureAwait(false);
            (written, skipped) = (written + result.Written, skipped + result.Skipped);
            if (page.Count < PageSize)
            {
                break;
            }

            after = page[^1].ListingId;
        }

        var plan = await PlanAsync(services, cancellationToken).ConfigureAwait(false);
        var hidden = await HideOrphansAsync(listings, maintenance, plan.Orphans, cancellationToken).ConfigureAwait(false);
        return new RebuildResult(location, written, skipped, hidden);
    }

    private static async Task<int> HideOrphansAsync(ListingService listings, ISearchIndexMaintenance maintenance, IReadOnlyList<IndexStateEntry> orphans, CancellationToken cancellationToken)
    {
        var hidden = 0;
        foreach (var orphan in orphans)
        {
            if (await listings.FindVersionAsync(orphan.ListingId, cancellationToken).ConfigureAwait(false) is null
                && await maintenance.RemoveOrphanAsync(orphan, cancellationToken).ConfigureAwait(false))
            {
                hidden++;
            }
        }

        return hidden;
    }
}

public sealed record ReconciliationResult(ReconciliationPlan Plan, RepublishResult Republished, int OrphansHidden);

public sealed record RebuildResult(int LocationEvents, int ListingsRepublished, int ListingsSkipped, int OrphansHidden);
