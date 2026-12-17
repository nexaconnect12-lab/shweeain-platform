namespace ShweEain.Search.Application;

/// <summary>A listing's version in its source (Listing module) and whether search should show it.</summary>
public sealed record SourceListingVersion(Guid ListingId, long Version, bool Visible);

/// <summary>
/// A row of <c>search.index_state</c> (last applied version, hidden or not) with the version of the listing's read-model
/// row, if there is one (<paramref name="RowVersion"/> null when <c>room_listing_index</c> has no row).
/// </summary>
public sealed record IndexStateEntry(Guid ListingId, long Version, bool Deleted, long? RowVersion = null);

/// <summary>What reconciliation does with one listing.</summary>
public enum ReconciliationAction
{
    /// <summary>Source and index agree.</summary>
    None,

    /// <summary>The index is behind (missing or older): republishing the source state repairs it.</summary>
    Republish,

    /// <summary>
    /// Same version but a different state (visible vs hidden, or a missing or outdated read-model row), or the index is
    /// ahead of the source (a forged or replayed event, THREAT_MODEL T-26). A republished event at the source version would
    /// be skipped as stale, so the index version is first rewound to just below it, then the source state is republished.
    /// </summary>
    Rewind,

    /// <summary>A visible index row with no source listing: hidden.</summary>
    HideOrphan,
}

/// <summary>A rewind target: the listing and the source version its republished event will carry.</summary>
public sealed record RewindItem(Guid ListingId, long SourceVersion);

/// <summary>
/// What reconciliation found (DOMAIN_EVENTS.md §7). <c>Ahead</c> is the part of <c>Rewind</c> where the index was newer
/// than the source; it is reported separately because it points at a forged or replayed event.
/// </summary>
public sealed record ReconciliationPlan(
    IReadOnlyList<Guid> Republish,
    IReadOnlyList<RewindItem> Rewind,
    IReadOnlyList<Guid> Ahead,
    IReadOnlyList<IndexStateEntry> Orphans,
    int SourceCount,
    int IndexCount);

public static class ReconciliationPlanner
{
    /// <summary>
    /// Decides one listing. Events still in flight make the index look behind; republishing them is harmless because the
    /// indexer applies each version once. A hidden listing the index has never seen is republished too, so the index
    /// records its version (a tombstone) and an older snapshot still queued somewhere can never show it (T-03).
    /// </summary>
    public static ReconciliationAction Classify(SourceListingVersion? source, IndexStateEntry? index)
    {
        if (source is null)
        {
            return index is { Deleted: false } ? ReconciliationAction.HideOrphan : ReconciliationAction.None;
        }

        if (index is null || index.Version < source.Version)
        {
            return ReconciliationAction.Republish;
        }

        if (index.Version > source.Version)
        {
            return ReconciliationAction.Rewind;
        }

        var consistent = source.Visible
            ? !index.Deleted && index.RowVersion == index.Version
            : index.Deleted && index.RowVersion is null;
        return consistent ? ReconciliationAction.None : ReconciliationAction.Rewind;
    }

    /// <summary>Collects decisions into a plan; feed it every listing ID seen on either side exactly once.</summary>
    public sealed class Builder
    {
        private readonly List<Guid> _republish = [];
        private readonly List<RewindItem> _rewind = [];
        private readonly List<Guid> _ahead = [];
        private readonly List<IndexStateEntry> _orphans = [];
        private int _sources;
        private int _indexed;

        public void Add(SourceListingVersion? source, IndexStateEntry? index)
        {
            _sources += source is null ? 0 : 1;
            _indexed += index is null ? 0 : 1;
            switch (Classify(source, index))
            {
                case ReconciliationAction.Republish:
                    _republish.Add(source!.ListingId);
                    break;
                case ReconciliationAction.Rewind:
                    _rewind.Add(new RewindItem(source!.ListingId, source.Version));
                    if (index!.Version > source.Version)
                    {
                        _ahead.Add(source.ListingId);
                    }

                    break;
                case ReconciliationAction.HideOrphan:
                    _orphans.Add(index!);
                    break;
            }
        }

        public ReconciliationPlan Build() => new(_republish, _rewind, _ahead, _orphans, _sources, _indexed);
    }

    /// <summary>Compares two complete sets (tests and small data); <c>Core.Tools</c> streams pages through <see cref="Builder"/>.</summary>
    public static ReconciliationPlan Compare(IReadOnlyCollection<SourceListingVersion> source, IReadOnlyCollection<IndexStateEntry> index)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(index);
        var indexed = index.ToDictionary(e => e.ListingId);
        var builder = new Builder();
        foreach (var s in source)
        {
            builder.Add(s, indexed.Remove(s.ListingId, out var e) ? e : null);
        }

        foreach (var e in indexed.Values.OrderBy(e => e.ListingId.ToString(), StringComparer.Ordinal))
        {
            builder.Add(null, e);
        }

        return builder.Build();
    }
}

/// <summary>Operations on the search index for reconciliation and rebuild (Core.Tools, run with the migrator role).</summary>
public interface ISearchIndexMaintenance
{
    /// <summary>
    /// Index state rows (with their read-model row version) with an ID after <paramref name="after"/>, in PostgreSQL uuid
    /// order.
    /// </summary>
    Task<IReadOnlyList<IndexStateEntry>> ListIndexStateAsync(Guid? after, int limit, CancellationToken cancellationToken);

    /// <summary>
    /// Sets each listing's recorded version to at most <c>SourceVersion − 1</c> (a missing row is created hidden at that
    /// version), so the republished source state applies while anything older stays blocked.
    /// </summary>
    Task RewindAsync(IReadOnlyCollection<RewindItem> items, CancellationToken cancellationToken);

    /// <summary>
    /// Hides an orphan (deletes its read-model and distance rows, marks it hidden at the same version) if its index state
    /// is still what reconciliation saw. Returns false when it changed in the meantime.
    /// </summary>
    Task<bool> RemoveOrphanAsync(IndexStateEntry orphan, CancellationToken cancellationToken);

    /// <summary>
    /// Sets the replicated location records' versions to 0 (rebuild), so republished location events apply again. The
    /// rows stay and keep serving search meanwhile.
    /// </summary>
    Task ResetLocationVersionsAsync(CancellationToken cancellationToken);
}
