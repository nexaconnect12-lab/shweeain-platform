using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RabbitMQ.Client;
using ShweEain.BuildingBlocks.Infrastructure.Messaging;
using ShweEain.Search.Application;
using ShweEain.Search.Infrastructure.Persistence;

namespace ShweEain.Search.Bench;

/// <summary>
/// Measures NFR-PERF-04 and the matching part of NFR-PERF-05 against a running Search.Indexer: publishes listing events
/// at a fixed rate and times, from just before the publish until a poll sees the committed result, (1) the listing in
/// the index, (2) the listing gone after a pause, (3) the listing checked against every saved search. The poll interval
/// is part of the numbers. The outbox relay before and the notification step after are not.
/// </summary>
internal static class SyncBenchmark
{
    private const int PollMilliseconds = 20;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly JsonSerializerOptions Indented = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static async Task<bool> RunAsync(IHost host, BenchDataset dataset, int seed, int rate, int seconds, int savedSearches, string outDirectory)
    {
        await PrepareAsync(host, dataset, seed, savedSearches).ConfigureAwait(false);
        var connection = await host.Services.GetRequiredService<IRabbitMqConnection>().GetAsync(CancellationToken.None).ConfigureAwait(false);
        var channel = await connection.CreateChannelAsync(new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true)).ConfigureAwait(false);
        await using var closing = channel.ConfigureAwait(false);

        var watch = Stopwatch.StartNew();
        var show = new ConcurrentDictionary<Guid, double>();
        var hide = new ConcurrentDictionary<Guid, double>();
        var match = new ConcurrentDictionary<Guid, double>();
        var toPause = new ConcurrentQueue<ListingSnapshotContract>();
        var snapshots = new ConcurrentDictionary<Guid, ListingSnapshotContract>();
        List<double> shown = [], hidden = [], matched = [];
        var total = rate * seconds;
        var published = 0;
        using var stop = new CancellationTokenSource();

        var poller = Task.Run(async () =>
        {
            await using var scope = host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<SearchDbContext>();
            while (!stop.IsCancellationRequested)
            {
                Guid[] waitingShow = [.. show.Keys], waitingHide = [.. hide.Keys], waitingMatch = [.. match.Keys];
                if (waitingShow.Length + waitingHide.Length + waitingMatch.Length > 0)
                {
                    var asked = waitingShow.Concat(waitingHide).ToArray();
                    var visible = (await db.Database.SqlQuery<Guid>($"SELECT listing_id AS \"Value\" FROM search.room_listing_index WHERE listing_id = ANY({asked})").ToListAsync().ConfigureAwait(false)).ToHashSet();

                    // Checked = indexed at least once and no longer waiting for the matcher.
                    var checkedIds = (await db.Database.SqlQuery<Guid>($"""
                        SELECT s.listing_id AS "Value" FROM search.index_state s
                        WHERE s.listing_id = ANY({waitingMatch}) AND NOT EXISTS (SELECT 1 FROM alert.listing_candidate c WHERE c.listing_id = s.listing_id)
                        """).ToListAsync().ConfigureAwait(false)).ToHashSet();
                    var now = watch.Elapsed.TotalMilliseconds;
                    foreach (var id in waitingShow.Where(visible.Contains))
                    {
                        show.TryRemove(id, out var since);
                        shown.Add(now - since);
                        if (shown.Count % 2 == 0)
                        {
                            toPause.Enqueue(snapshots[id]);
                        }
                    }

                    foreach (var id in waitingHide.Where(id => !visible.Contains(id)))
                    {
                        hide.TryRemove(id, out var since);
                        hidden.Add(now - since);
                    }

                    foreach (var id in waitingMatch.Where(checkedIds.Contains))
                    {
                        match.TryRemove(id, out var since);
                        matched.Add(now - since);
                    }
                }

                await Task.Delay(PollMilliseconds).ConfigureAwait(false);
            }
        });

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1.0 / rate));
        while (published < total && await timer.WaitForNextTickAsync().ConfigureAwait(false))
        {
            // Indexes far above the seeded ones: always new listings; the run's start time makes repeated runs differ too.
            var snapshot = dataset.Listing(HashCode.Combine(seed, Environment.ProcessId), 10_000_000 + published, DateTimeOffset.UtcNow);
            snapshots[snapshot.ListingId] = snapshot;
            show[snapshot.ListingId] = match[snapshot.ListingId] = watch.Elapsed.TotalMilliseconds;
            await PublishAsync(channel, "listing.published", snapshot, 1, new { snapshot, extras = (object?)null }).ConfigureAwait(false);
            published++;
            while (toPause.TryDequeue(out var pause))
            {
                hide[pause.ListingId] = watch.Elapsed.TotalMilliseconds;
                await PublishAsync(channel, "listing.paused", pause, 2, new { }).ConfigureAwait(false);
            }
        }

        // Whatever has not arrived after another 90 s (above every target) is reported as missing.
        var deadline = watch.Elapsed + TimeSpan.FromSeconds(90);
        while ((!show.IsEmpty || !hide.IsEmpty || !match.IsEmpty) && watch.Elapsed < deadline && !poller.IsCompleted)
        {
            await Task.Delay(100).ConfigureAwait(false);
        }

        await stop.CancelAsync().ConfigureAwait(false);
        await poller.ConfigureAwait(false);
        await using var last = host.Services.CreateAsyncScope();
        var alerts = await last.ServiceProvider.GetRequiredService<SearchDbContext>().AlertDeliveries.CountAsync().ConfigureAwait(false);
        var report = new
        {
            rate,
            seconds,
            savedSearches,
            published,
            pollMilliseconds = PollMilliseconds,
            shown = Summary(shown, show.Count),
            hidden = Summary(hidden, hide.Count),
            matched = Summary(matched, match.Count),
            alerts,
        };
        var text = JsonSerializer.Serialize(report, Indented);
        await File.WriteAllTextAsync(Path.Combine(outDirectory, "sync.json"), text).ConfigureAwait(false);
        Console.WriteLine(text);
        return show.IsEmpty && hide.IsEmpty && match.IsEmpty;
    }

    /// <summary>Replaces the saved searches and drops the matcher's backlog left by seeding.</summary>
    private static async Task PrepareAsync(IHost host, BenchDataset dataset, int seed, int savedSearches)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SearchDbContext>();
        await db.Database.ExecuteSqlRawAsync("DELETE FROM alert.listing_candidate; DELETE FROM alert.alert_delivery; DELETE FROM alert.outbox; DELETE FROM alert.saved_search;").ConfigureAwait(false);
        var random = new Random(seed);
        var now = DateTimeOffset.UtcNow;
        var open = dataset.Stations.Where(s => s.OpenedOn.Year < 2030).ToArray();
        for (var i = 0; i < savedSearches; i++)
        {
            // Mostly stations with a budget, some whole lines, some without a place.
            var kind = random.NextDouble();
            var basis = random.NextDouble() < 0.7 ? "per_room" : "per_person";
            var max = 600 + (random.Next(15) * 100);
            object? location = kind < 0.75
                ? new { stations = Enumerable.Range(0, random.Next(1, 4)).Select(_ => open[random.Next(open.Length)].StationId).Distinct().ToArray(), maxDistanceM = random.NextDouble() < 0.5 ? 500 : 1000 }
                : kind < 0.9 ? new { lines = new[] { dataset.Lines[random.Next(dataset.Lines.Count)].Code }, maxDistanceM = 500 } : null;
            var filter = new Dictionary<string, object?> { ["filterVersion"] = 1, ["country"] = BenchDataset.Country, ["price"] = new { basis, max } };
            if (location is not null)
            {
                filter["location"] = location;
            }

            if (random.NextDouble() < 0.4)
            {
                filter["roomTypes"] = new[] { random.NextDouble() < 0.5 ? "master" : "common" };
            }

            db.SavedSearches.Add(new SavedSearchRow
            {
                Id = Guid.CreateVersion7(now.AddSeconds(-i)),
                UserId = Guid.NewGuid(),
                Name = $"Bench {i}",
                Filter = JsonSerializer.Serialize(filter, Json),
                CountryCode = BenchDataset.Country,
                PriceBasis = basis,
                PriceMax = max,
                Frequency = "instant",
                AlertsEnabled = true,
                CreatedAt = now,
                UpdatedAt = now,
            });
            if (i % 1000 == 999)
            {
                await db.SaveChangesAsync().ConfigureAwait(false);
                db.ChangeTracker.Clear();
            }
        }

        await db.SaveChangesAsync().ConfigureAwait(false);
        await db.Database.ExecuteSqlRawAsync("ANALYZE alert.saved_search;").ConfigureAwait(false);
    }

    private static async Task PublishAsync(IChannel channel, string type, ListingSnapshotContract snapshot, long version, object data)
    {
        var now = DateTimeOffset.UtcNow;
        var id = Guid.CreateVersion7(now);
        var body = JsonSerializer.SerializeToUtf8Bytes(new
        {
            EventId = id,
            EventType = type,
            EventVersion = 1,
            OccurredAt = now,
            AggregateId = snapshot.ListingId,
            AggregateVersion = version,
            CorrelationId = (string?)null,
            snapshot.CountryCode,
            Priority = type == "listing.paused" ? "visibility" : "normal",
            Data = data,
        }, Json);
        var properties = new BasicProperties { MessageId = id.ToString(), Type = type, ContentType = "application/json", DeliveryMode = DeliveryModes.Persistent };
        await channel.BasicPublishAsync(EventExchanges.Listing, type, mandatory: true, properties, body).ConfigureAwait(false);
    }

    private static object Summary(List<double> values, int missing)
    {
        values.Sort();
        double At(double q) => values.Count == 0 ? double.NaN : Math.Round(values[(int)Math.Ceiling(q * values.Count) - 1], 0);
        return values.Count == 0
            ? new { count = 0, missing }
            : new { count = values.Count, missing, p50 = At(0.5), p95 = At(0.95), p99 = At(0.99), max = At(1) };
    }
}
