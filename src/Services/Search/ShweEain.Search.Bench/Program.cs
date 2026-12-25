using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ShweEain.BuildingBlocks.Infrastructure;
using ShweEain.Search.Application;
using ShweEain.Search.Bench;
using ShweEain.Search.Infrastructure;
using ShweEain.Search.Infrastructure.Persistence;

// Usage (scripts/bench/run-search-bench.ps1 runs it with the connection in Postgres__* environment variables):
//   ShweEain.Search.Bench seed [--listings 100000] [--seed 20261217] [--radius 2000] [--out <dir>]
//   ShweEain.Search.Bench sync [--rate 5] [--seconds 40] [--saved-searches 10000] [--seed 20261217] [--out <dir>]
//     times listing events through a running Search.Indexer (SyncBenchmark; needs RabbitMq__* as well); same --seed as seed
// Runs only against a fresh, marked benchmark database on this machine (loopback host and shweeain.bench = 'on').
// Migrates the search schema, writes the synthetic location replica and listings through the real index writers, and
// writes <dir>/bench-data.json (station IDs, line codes, area IDs, postal codes) for the k6 script.
// Exit codes: 0 success, 2 usage or refused database, 3 database error, 4 events that never arrived (sync).

var options = ParseArgs(args);
if (options is null)
{
    Console.Error.WriteLine("Usage: ShweEain.Search.Bench seed [--listings <n>] [--seed <n>] [--radius <m>] [--out <dir>]");
    Console.Error.WriteLine("       ShweEain.Search.Bench sync [--rate <events/s>] [--seconds <n>] [--saved-searches <n>] [--seed <n>] [--out <dir>]");
    return 2;
}

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { Args = [], EnvironmentName = "Benchmark", ApplicationName = "shweeain-search-bench" });
builder.AddPostgres();
builder.AddSearchDatabase();
builder.AddSearchMaintenance();
builder.Services.AddSingleton(Options.Create(new SearchIndexerOptions { StationDistanceMeters = options.Radius }));
builder.Services.AddScoped<IListingIndexWriter, ListingIndexWriter>();
builder.Services.AddScoped<ILocationIndexWriter, LocationIndexWriter>();
if (options.Sync)
{
    builder.AddRabbitMq();
}

using var host = builder.Build();

try
{
    var postgres = host.Services.GetRequiredService<IOptions<PostgresOptions>>().Value;
    if (postgres.Host is not ("localhost" or "127.0.0.1" or "::1"))
    {
        Console.Error.WriteLine("Refused: the benchmark database must be on this machine (Postgres:Host localhost or 127.0.0.1).");
        return 2;
    }

    await using (var scope = host.Services.CreateAsyncScope())
    {
        var db = scope.ServiceProvider.GetRequiredService<SearchDbContext>();
        // Refuse anything but a database the benchmark script created and marked (ALTER DATABASE … SET shweeain.bench = 'on').
        var marker = await db.Database.SqlQuery<string>($"SELECT COALESCE(current_setting('shweeain.bench', true), '') AS \"Value\"").SingleAsync().ConfigureAwait(false);
        if (marker != "on")
        {
            Console.Error.WriteLine("Refused: this database is not marked as a benchmark database (shweeain.bench).");
            return 2;
        }

        if (options.Sync)
        {
            Directory.CreateDirectory(options.Out);
            return await SyncBenchmark.RunAsync(host, BenchDataset.CreateLocation(options.Seed), options.Seed, options.Rate, options.Seconds, options.SavedSearches, options.Out).ConfigureAwait(false) ? 0 : 4;
        }

        await host.Services.MigrateSearchDatabaseAsync(CancellationToken.None).ConfigureAwait(false);
        if (await db.Listings.AnyAsync().ConfigureAwait(false))
        {
            Console.Error.WriteLine("Refused: the benchmark database is already seeded; recreate the container (run-search-bench.ps1 -ReplaceContainer).");
            return 2;
        }

        await StationDistanceRadius.EnsureAsync(db, options.Radius, TimeSpan.FromMinutes(5), CancellationToken.None).ConfigureAwait(false);
    }

    var watch = Stopwatch.StartNew();
    var dataset = BenchDataset.CreateLocation(options.Seed);
    await using (var scope = host.Services.CreateAsyncScope())
    {
        var writer = scope.ServiceProvider.GetRequiredService<ILocationIndexWriter>();
        foreach (var area in dataset.Areas)
        {
            await writer.UpsertAreaAsync(BenchDataset.Country, area, 1, CancellationToken.None).ConfigureAwait(false);
        }

        foreach (var line in dataset.Lines)
        {
            await writer.UpsertLineAsync(BenchDataset.Country, line, 1, CancellationToken.None).ConfigureAwait(false);
        }

        foreach (var station in dataset.Stations)
        {
            await writer.UpsertStationAsync(BenchDataset.Country, station, 1, CancellationToken.None).ConfigureAwait(false);
        }

        foreach (var postal in dataset.PostalPoints)
        {
            await writer.UpsertPostalPointAsync(BenchDataset.Country, postal, 1, CancellationToken.None).ConfigureAwait(false);
        }
    }

    Console.WriteLine($"Location: {dataset.Areas.Count} areas, {dataset.Lines.Count} lines, {dataset.Stations.Count} stations ({dataset.Stations.Count(s => s.Lines.Count > 1)} interchanges), {dataset.PostalPoints.Count} postal points ({watch.Elapsed.TotalSeconds:0.0} s).");

    var now = DateTimeOffset.UtcNow;
    var written = 0;
    await Parallel.ForEachAsync(Enumerable.Range(0, options.Listings), new ParallelOptions { MaxDegreeOfParallelism = 8 }, async (i, ct) =>
    {
        await using var scope = host.Services.CreateAsyncScope();
        var snapshot = dataset.Listing(options.Seed, i, now);
        var document = BenchDataset.WithProfile(snapshot, ListingIndexProjection.Build(snapshot), options.Seed, i);
        await scope.ServiceProvider.GetRequiredService<IListingIndexWriter>().UpsertAsync(document, 1, ct).ConfigureAwait(false);
        var done = Interlocked.Increment(ref written);
        if (done % 10_000 == 0)
        {
            Console.WriteLine($"  {done} listings ({watch.Elapsed.TotalSeconds:0} s)");
        }
    }).ConfigureAwait(false);

    await using (var scope = host.Services.CreateAsyncScope())
    {
        var db = scope.ServiceProvider.GetRequiredService<SearchDbContext>();
        await db.Database.ExecuteSqlRawAsync("ANALYZE search.room_listing_index; ANALYZE search.listing_station_distance; ANALYZE search.transit_station; ANALYZE search.postal_point;").ConfigureAwait(false);
    }

    Directory.CreateDirectory(options.Out);
    var data = new
    {
        seed = options.Seed,
        listings = options.Listings,
        stations = dataset.Stations.Where(s => s.OpenedOn.Year < 2030).Select(s => s.StationId).ToArray(),
        stationNames = dataset.Stations.Select(s => s.Name.En).ToArray(),
        lines = dataset.Lines.Select(l => l.Code).ToArray(),
        areas = dataset.Areas.Where(a => a.Type == "planning_area").Select(a => a.AreaId).ToArray(),
        postalCodes = dataset.PostalPoints.Take(500).Select(p => p.PostalCode).ToArray(),
    };
    await File.WriteAllTextAsync(Path.Combine(options.Out, "bench-data.json"), JsonSerializer.Serialize(data)).ConfigureAwait(false);
    Console.WriteLine($"Seeded {written} listings in {watch.Elapsed.TotalSeconds:0} s; wrote {Path.Combine(options.Out, "bench-data.json")}.");
    return 0;
}
catch (Exception ex) when (ex is Npgsql.NpgsqlException or DbUpdateException or TimeoutException)
{
    Console.Error.WriteLine($"Database error: {ex.Message}");
    return 3;
}

static BenchArgs? ParseArgs(string[] args)
{
    if (args.Length == 0 || args[0] is not ("seed" or "sync") || args.Length % 2 == 0)
    {
        return null;
    }

    var result = new BenchArgs(100_000, 20261217, Path.Combine(Path.GetTempPath(), "shweeain-bench"), 2000, args[0] == "sync", 5, 40, 10_000);
    for (var i = 1; i < args.Length; i += 2)
    {
        var value = args[i + 1];
        result = args[i] switch
        {
            "--listings" when int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is > 0 and <= 2_000_000 => result with { Listings = n },
            "--seed" when int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var s) => result with { Seed = s },
            "--out" => result with { Out = value },
            "--radius" when int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var m) && m is >= 100 and <= 5000 => result with { Radius = m },
            "--rate" when int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var r) && r is > 0 and <= 200 => result with { Rate = r },
            "--seconds" when int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var d) && d is > 0 and <= 3600 => result with { Seconds = d },
            "--saved-searches" when int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var q) && q is >= 0 and <= 200_000 => result with { SavedSearches = q },
            _ => null!,
        };
        if (result is null)
        {
            return null;
        }
    }

    return result;
}

internal sealed record BenchArgs(int Listings, int Seed, string Out, int Radius, bool Sync, int Rate, int Seconds, int SavedSearches);
