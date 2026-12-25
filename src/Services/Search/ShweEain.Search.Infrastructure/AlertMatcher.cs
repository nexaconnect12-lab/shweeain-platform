using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ShweEain.Search.Application;
using ShweEain.Search.Infrastructure.Persistence;

namespace ShweEain.Search.Infrastructure;

/// <summary>What one matcher pass did.</summary>
public sealed record AlertPassResult(int Listings, int SavedSearchAlerts, int Requests, int WantedAlerts);

/// <summary>
/// Matches newly visible listings against saved searches, and newly active Room Wanted requests against live listings
/// (ADR-0016, DOMAIN_EVENTS.md §6). Each batch is one transaction: the candidates are claimed with
/// <c>FOR UPDATE SKIP LOCKED</c>, alerts are deduplicated by their table's key, and each new alert writes
/// <c>alert.matched</c> to <c>alert.outbox</c> in the same transaction, so a crash repeats a batch without duplicates.
/// </summary>
internal sealed class AlertMatching(SearchDbContext db, SqlSearchReadModel readModel, SearchOptions searchOptions, AlertOptions options, TimeProvider clock)
{
    /// <summary>Saved searches read at a time; most are dropped in memory (<see cref="MatchPrefilter"/>).</summary>
    private const int SavedSearchPageSize = 1000;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<AlertPassResult> RunOnceAsync(CancellationToken cancellationToken)
    {
        var (listings, searchAlerts) = await MatchListingsAsync(cancellationToken).ConfigureAwait(false);
        var (requests, wantedAlerts) = await MatchRequestsAsync(cancellationToken).ConfigureAwait(false);
        return new AlertPassResult(listings, searchAlerts, requests, wantedAlerts);
    }

    /// <summary>Marks saved rooms that are no longer live and drops those unavailable for longer than the retention.</summary>
    public async Task<int> CleanUpAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var cutoff = now.AddDays(-options.UnavailableRetentionDays);
        await db.Database.ExecuteSqlAsync($"""
            UPDATE alert.saved_listing s SET unavailable_since = {now}
            WHERE s.unavailable_since IS NULL
              AND NOT EXISTS (SELECT 1 FROM search.room_listing_index r WHERE r.listing_id = s.listing_id AND r.expires_at > {now})
            """, cancellationToken).ConfigureAwait(false);
        await db.Database.ExecuteSqlAsync($"""
            UPDATE alert.saved_listing s SET unavailable_since = NULL
            WHERE s.unavailable_since IS NOT NULL
              AND EXISTS (SELECT 1 FROM search.room_listing_index r WHERE r.listing_id = s.listing_id AND r.expires_at > {now})
            """, cancellationToken).ConfigureAwait(false);
        var published = now.AddDays(-7);
        await db.Database.ExecuteSqlAsync($"DELETE FROM alert.outbox WHERE published_at < {published}", cancellationToken).ConfigureAwait(false);
        return await db.Database.ExecuteSqlAsync($"DELETE FROM alert.saved_listing WHERE unavailable_since < {cutoff}", cancellationToken).ConfigureAwait(false);
    }

    private async Task<(int Listings, int Alerts)> MatchListingsAsync(CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var batch = await db.Database.SqlQuery<Guid>($"""
            SELECT listing_id AS "Value" FROM alert.listing_candidate ORDER BY enqueued_at, listing_id LIMIT {options.CandidateBatchSize} FOR UPDATE SKIP LOCKED
            """).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (batch.Count == 0)
        {
            return (0, 0);
        }

        var ids = batch.ToArray();
        var facts = await db.Database.SqlQuery<ListingFacts>($"""
            SELECT listing_id AS "ListingId", advertiser_id AS "AdvertiserId", country_code AS "CountryCode", price_basis AS "PriceBasis",
                   price_amount AS "PriceAmount", title_en AS "TitleEn", title_my AS "TitleMy"
            FROM search.room_listing_index WHERE listing_id = ANY({ids})
            """).ToListAsync(cancellationToken).ConfigureAwait(false);
        var alerts = 0;
        if (facts.Count > 0)
        {
            var now = clock.GetUtcNow();
            var today = Today(now);
            var byId = facts.ToDictionary(f => f.ListingId);
            var countries = facts.Select(f => f.CountryCode).Distinct().ToArray();
            var bases = facts.Select(f => f.PriceBasis).Distinct().ToArray();
            var minPrice = facts.Min(f => f.PriceAmount);
            var live = facts.Select(f => f.ListingId).ToArray();
            var prefilter = await MatchPrefilter.LoadAsync(db, live, searchOptions, cancellationToken).ConfigureAwait(false);
            var after = Guid.Empty;
            while (true)
            {
                var page = await db.SavedSearches.FromSql($"""
                    SELECT * FROM alert.saved_search
                    WHERE alerts_enabled AND country_code = ANY({countries}) AND (price_basis IS NULL OR price_basis = ANY({bases}))
                      AND (price_max IS NULL OR price_max >= {minPrice}) AND id > {after}
                    ORDER BY id LIMIT {SavedSearchPageSize}
                    """).AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
                if (page.Count == 0)
                {
                    break;
                }

                after = page[^1].Id;
                var candidates = page
                    .Select(s => (Search: s, Filter: JsonSerializer.Deserialize<SearchFilter>(s.Filter, SearchJson.Options)! with { ViewerId = s.UserId, Sort = null }))
                    .Where(c => prefilter.CouldMatch(c.Filter));
                foreach (var chunk in candidates.Chunk(options.MatchChunkSize))
                {
                    alerts += await MatchChunkAsync(chunk, byId, live, now, today, cancellationToken).ConfigureAwait(false);
                }

                if (page.Count < SavedSearchPageSize)
                {
                    break;
                }
            }
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await db.ListingCandidates.Where(c => ids.Contains(c.ListingId)).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return (batch.Count, alerts);
    }

    /// <summary>Runs one chunk of saved searches against the listings and writes the new alerts; returns how many.</summary>
    private async Task<int> MatchChunkAsync(
        (SavedSearchRow Search, SearchFilter Filter)[] chunk, Dictionary<Guid, ListingFacts> byId, Guid[] live, DateTimeOffset now, DateOnly today, CancellationToken cancellationToken)
    {
        var filters = chunk.Select(c => (c.Filter, new ResolvedLocation(today, c.Search.PostalLatitude, c.Search.PostalLongitude))).ToList();

        // One's own listing never alerts.
        var matches = (await readModel.MatchAsync(filters, live, now, cancellationToken).ConfigureAwait(false))
            .Where(m => byId[m.ListingId].AdvertiserId != chunk[m.Index].Search.UserId).ToList();
        if (matches.Count == 0)
        {
            return 0;
        }

        // One statement per chunk, not a call per alert.
        var searchIds = matches.Select(m => chunk[m.Index].Search.Id).ToArray();
        var listingIds = matches.Select(m => m.ListingId).ToArray();
        var userIds = matches.Select(m => chunk[m.Index].Search.UserId).ToArray();
        var inserted = await db.Database.SqlQuery<NewDelivery>($"""
            INSERT INTO alert.alert_delivery (saved_search_id, listing_id, user_id, delivered_at)
            SELECT s, l, u, {now} FROM unnest({searchIds}, {listingIds}, {userIds}) AS m(s, l, u) ON CONFLICT DO NOTHING
            RETURNING saved_search_id AS "SavedSearchId", listing_id AS "ListingId"
            """).ToListAsync(cancellationToken).ConfigureAwait(false);
        var searches = chunk.ToDictionary(c => c.Search.Id, c => c.Search);
        foreach (var (savedSearchId, listingId) in inserted)
        {
            var search = searches[savedSearchId];
            var listing = byId[listingId];
            Outbox(search.Id, listing.CountryCode, now, new
            {
                Kind = AlertValues.SavedSearchKind,
                search.UserId,
                SavedSearchId = search.Id,
                SavedSearchName = search.Name,
                ListingId = listingId,
                search.Frequency,
                listing.TitleEn,
                listing.TitleMy,
            });
        }

        return inserted.Count;
    }

    private async Task<(int Requests, int Alerts)> MatchRequestsAsync(CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var batch = await db.Database.SqlQuery<Guid>($"""
            SELECT request_id AS "Value" FROM alert.wanted_candidate ORDER BY enqueued_at, request_id LIMIT {options.CandidateBatchSize} FOR UPDATE SKIP LOCKED
            """).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (batch.Count == 0)
        {
            return (0, 0);
        }

        var ids = batch.ToArray();
        var now = clock.GetUtcNow();
        var today = Today(now);
        var requests = await db.WantedRequests.AsNoTracking()
            .Where(w => ids.Contains(w.RequestId) && w.Active && w.ExpiresAt > now)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var alerts = 0;
        foreach (var request in requests)
        {
            var filter = JsonSerializer.Deserialize<SearchFilter>(request.Filter!, SearchJson.Options)!;
            var listings = await readModel.FittingListingsAsync(filter, new ResolvedLocation(today), now, request.OwnerId, options.WantedMaxListings, cancellationToken).ConfigureAwait(false);

            // One alert per advertiser, naming their newest listing that fits.
            foreach (var (listingId, advertiserId) in listings.DistinctBy(l => l.AdvertiserId))
            {
                var inserted = await db.Database.ExecuteSqlAsync($"""
                    INSERT INTO alert.wanted_alert (request_id, advertiser_id, listing_id, delivered_at)
                    VALUES ({request.RequestId}, {advertiserId}, {listingId}, {now}) ON CONFLICT DO NOTHING
                    """, cancellationToken).ConfigureAwait(false);
                if (inserted == 1)
                {
                    Outbox(request.RequestId, request.CountryCode, now, new
                    {
                        Kind = AlertValues.WantedRequestKind,
                        UserId = advertiserId,
                        request.RequestId,
                        ListingId = listingId,
                        Frequency = AlertValues.Instant,
                    });
                    alerts++;
                }
            }
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await db.WantedCandidates.Where(c => ids.Contains(c.RequestId)).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return (batch.Count, alerts);
    }

    private void Outbox(Guid aggregateId, string countryCode, DateTimeOffset now, object data)
    {
        var id = Guid.CreateVersion7(now);
        var payload = JsonSerializer.Serialize(new
        {
            EventId = id,
            EventType = AlertValues.MatchedEvent,
            EventVersion = 1,
            OccurredAt = now,
            AggregateId = aggregateId,
            AggregateVersion = 1L,
            CorrelationId = (string?)null,
            CountryCode = countryCode,
            Priority = "normal",
            Data = data,
        }, Json);
        db.AlertOutbox.Add(new AlertOutboxMessage
        {
            Id = id,
            EventType = AlertValues.MatchedEvent,
            EventVersion = 1,
            AggregateId = aggregateId,
            AggregateVersion = 1,
            Priority = "normal",
            Payload = payload,
            OccurredAt = now,
        });
    }

    private DateOnly Today(DateTimeOffset now) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(searchOptions.Location.TimeZoneId)).DateTime);

    private sealed record NewDelivery(Guid SavedSearchId, Guid ListingId);

    private sealed record ListingFacts(Guid ListingId, Guid AdvertiserId, string CountryCode, string PriceBasis, decimal PriceAmount, string? TitleEn, string? TitleMy);
}

/// <summary>Runs <see cref="AlertMatching"/> every <c>Alerts:PollIntervalMilliseconds</c>, and its clean-up hourly.</summary>
internal sealed partial class AlertMatcherService(IServiceScopeFactory scopes, AlertOptions options, TimeProvider clock, ILogger<AlertMatcherService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var nextCleanUp = clock.GetUtcNow();
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var matching = scope.ServiceProvider.GetRequiredService<AlertMatching>();
                AlertPassResult result;
                do
                {
                    result = await matching.RunOnceAsync(stoppingToken).ConfigureAwait(false);
                    if (result.SavedSearchAlerts + result.WantedAlerts > 0)
                    {
                        LogMatched(logger, result.Listings, result.SavedSearchAlerts, result.Requests, result.WantedAlerts);
                    }
                }
                while (result.Listings == options.CandidateBatchSize || result.Requests == options.CandidateBatchSize);

                if (clock.GetUtcNow() >= nextCleanUp)
                {
                    await matching.CleanUpAsync(stoppingToken).ConfigureAwait(false);
                    nextCleanUp = clock.GetUtcNow().AddHours(1);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // Logged and retried on the next pass; candidates stay queued.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogFailed(logger, ex);
            }

            try
            {
                await Task.Delay(TimeSpan.FromMilliseconds(options.PollIntervalMilliseconds), clock, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Alert matcher: {Listings} listings → {SearchAlerts} saved-search alerts; {Requests} requests → {WantedAlerts} advertiser alerts.")]
    private static partial void LogMatched(ILogger logger, int listings, int searchAlerts, int requests, int wantedAlerts);

    [LoggerMessage(Level = LogLevel.Error, Message = "Alert matcher pass failed; retrying.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
