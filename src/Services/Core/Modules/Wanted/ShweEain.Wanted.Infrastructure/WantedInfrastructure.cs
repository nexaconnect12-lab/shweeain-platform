using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ShweEain.BuildingBlocks.Infrastructure.Persistence;
using ShweEain.Wanted.Application;
using ShweEain.Wanted.Domain;
using ShweEain.Wanted.Infrastructure.Persistence;
using Fields = ShweEain.Wanted.Infrastructure.Persistence.WantedDbContext.Fields;

namespace ShweEain.Wanted.Infrastructure;

internal sealed class WantedRepository(WantedDbContext db) : IWantedRepository
{
    /// <summary>Advisory lock class of the Wanted module (Listing uses 1401).</summary>
    private const int OwnerLockClass = 1501;

    private static readonly string[] OpenStates = ["pending_review", "active", "paused"];

    public void Add(WantedAd ad) => db.Ads.Add(ad);

    public void Remove(WantedAd ad) => db.Ads.Remove(ad);

    public Task<WantedAd?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.Ads.SingleOrDefaultAsync(a => a.Id == id, cancellationToken);

    public async Task<IReadOnlyList<WantedAd>> ListByOwnerAsync(Guid ownerId, int limit, CancellationToken cancellationToken) =>
        await db.Ads.Where(a => a.OwnerId == ownerId && a.DeletedAt == null)
            .OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id)
            .Take(limit)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<WantedAd>> ListAllByOwnerAsync(Guid ownerId, CancellationToken cancellationToken) =>
        await db.Ads.Where(a => a.OwnerId == ownerId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<int> CountOpenAsync(Guid ownerId, CancellationToken cancellationToken) =>
        db.Ads.CountAsync(a => a.OwnerId == ownerId && a.DeletedAt == null
            && (a.State == WantedState.PendingReview || a.State == WantedState.Active || a.State == WantedState.Paused), cancellationToken);

    public async Task<IReadOnlyList<WantedAd>> BrowseAsync(string countryCode, WantedBrowseQuery query, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var ads = Live(countryCode, now);
        if (query.Kinds.Count > 0)
        {
            var kinds = query.Kinds.ToArray();
            ads = ads.Where(a => kinds.Contains(a.Kind));
        }

        if (query.StationIds.Count > 0)
        {
            var stations = query.StationIds.ToArray();
            ads = ads.Where(a => EF.Property<int[]>(a, Fields.StationIds).Any(s => stations.Contains(s)));
        }

        if (query.Basis is { } basis && query.MinBudget is { } minBudget)
        {
            var text = Wire.Of(basis);
            ads = ads.Where(a => EF.Property<string?>(a, Fields.BudgetBasis) == text && EF.Property<decimal?>(a, Fields.BudgetMax) >= minBudget);
        }

        if (query.CursorFreshAt is { } freshAt && query.CursorId is { } id)
        {
            ads = ads.Where(a => EF.Functions.LessThan(ValueTuple.Create(a.FreshAt, a.Id), ValueTuple.Create((DateTimeOffset?)freshAt, id)));
        }

        return await ads.OrderByDescending(a => a.FreshAt).ThenByDescending(a => a.Id)
            .Take(query.Limit)
            .AsNoTracking()
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<WantedAd>> ListVisibleAsync(string countryCode, IReadOnlyCollection<Guid> ids, DateTimeOffset now, CancellationToken cancellationToken) =>
        await Live(countryCode, now)
            .Where(a => ids.Contains(a.Id))
            .AsNoTracking()
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyDictionary<DateOnly, int>> CountPublishedPerDayAsync(DateTimeOffset start, DateTimeOffset until, string timeZone, CancellationToken cancellationToken) =>
        await db.Database.SqlQuery<DayCount>($"""
            SELECT (published_at AT TIME ZONE {timeZone})::date AS "Day", count(*)::integer AS "Count"
            FROM wanted.wanted_ad WHERE published_at >= {start} AND published_at < {until} GROUP BY 1
            """).ToDictionaryAsync(d => d.Day, d => d.Count, cancellationToken).ConfigureAwait(false);

    private sealed record DayCount(DateOnly Day, int Count);

    public async Task<IReadOnlyList<WantedAd>> SearchAsync(WantedSearch search, int limit, CancellationToken cancellationToken)
    {
        WantedState[] states = search.State is { } state ? [state] : [WantedState.Active, WantedState.Paused];
        var query = db.Ads.AsNoTracking().Where(a => a.DeletedAt == null);
        query = search.Id is { } id
            ? query.Where(a => a.Id == id || (a.OwnerId == id && states.Contains(a.State)))
            : query.Where(a => states.Contains(a.State));
        if (search.Text is { } text)
        {
            var pattern = LikePattern.Containing(text);
            query = query.Where(a => EF.Functions.ILike(a.DescriptionEn!, pattern, LikePattern.Escape) || EF.Functions.ILike(a.DescriptionMy!, pattern, LikePattern.Escape));
        }

        if (search.Before is { } before)
        {
            query = query.Where(a => a.Id.CompareTo(before) < 0);
        }

        return await query.OrderByDescending(a => a.Id).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<WantedAd>> ListPendingReviewAsync(int limit, CancellationToken cancellationToken) =>
        await db.Ads.Where(a => a.State == WantedState.PendingReview && a.DeletedAt == null)
            .OrderBy(a => a.UpdatedAt).ThenBy(a => a.Id)
            .Take(limit)
            .AsNoTracking()
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<WantedAd>> DueForExpiryAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken) =>
        await db.Ads.Where(a => a.State == WantedState.Active && a.ExpiresAt <= now)
            .OrderBy(a => a.ExpiresAt)
            .Take(limit)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Guid>> ListErasableAsync(DateTimeOffset deletedBefore, DateTimeOffset endedBefore, Guid? after, int limit, CancellationToken cancellationToken)
    {
        var query = Erasable(deletedBefore, endedBefore);
        if (after is { } id)
        {
            query = query.Where(a => a.Id.CompareTo(id) > 0);
        }

        return await query.OrderBy(a => a.Id).Select(a => a.Id).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<int> EraseAsync(IReadOnlyCollection<Guid> ids, DateTimeOffset deletedBefore, DateTimeOffset endedBefore, CancellationToken cancellationToken) =>
        Erasable(deletedBefore, endedBefore).Where(a => ids.Contains(a.Id)).ExecuteDeleteAsync(cancellationToken);

    private IQueryable<WantedAd> Erasable(DateTimeOffset deletedBefore, DateTimeOffset endedBefore) =>
        db.Ads.Where(a => (a.State == WantedState.Found || a.State == WantedState.Expired || a.State == WantedState.Archived || a.State == WantedState.Rejected)
            && (a.OwnerDeletedAt != null || (a.DeletedAt != null && a.UpdatedAt <= deletedBefore) || a.UpdatedAt <= endedBefore));

    public async Task LockOwnerAsync(Guid ownerId, CancellationToken cancellationToken)
    {
        // A 32-bit digest of the ID: two owners sharing one only wait for each other, which is harmless.
        var bytes = ownerId.ToByteArray();
        var key = BitConverter.ToInt32(bytes, 0) ^ BitConverter.ToInt32(bytes, 4) ^ BitConverter.ToInt32(bytes, 8) ^ BitConverter.ToInt32(bytes, 12);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({OwnerLockClass}, {key})", cancellationToken).ConfigureAwait(false);
    }

    private IQueryable<WantedAd> Live(string countryCode, DateTimeOffset now) =>
        db.Ads.Where(a => a.CountryCode == countryCode && a.State == WantedState.Active && a.DeletedAt == null && a.ExpiresAt > now);
}

internal sealed class WantedUnitOfWork(WantedDbContext db) : IWantedUnitOfWork
{
    public async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        var strategy = db.Database.CreateExecutionStrategy();
        try
        {
            return await strategy.ExecuteAsync(
                work,
                static async (context, work, ct) =>
                {
                    var db = (WantedDbContext)context;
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
        catch (DbUpdateConcurrencyException ex)
        {
            throw new WantedDomainException("wanted.concurrent_change", "The ad was changed by someone else; reload and try again.", ex);
        }
    }
}

/// <summary>Expires ads past their validity every <c>Wanted:MaintenanceIntervalSeconds</c>.</summary>
internal sealed partial class WantedMaintenanceWorker(IServiceScopeFactory scopes, WantedOptions options, TimeProvider clock, ILogger<WantedMaintenanceWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.MaintenanceIntervalSeconds), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var expired = await scope.ServiceProvider.GetRequiredService<WantedService>().ExpireDueAsync(stoppingToken).ConfigureAwait(false);
                if (expired > 0)
                {
                    LogRun(expired);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                LogFailed(ex);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Wanted maintenance: {Expired} ads expired.")]
    private partial void LogRun(int expired);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Wanted maintenance failed; it runs again at the next interval.")]
    private partial void LogFailed(Exception ex);
}
