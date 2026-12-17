using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Npgsql;
using ShweEain.BuildingBlocks.Infrastructure;
using ShweEain.Core.Tools;
using ShweEain.Listing.Domain;
using ShweEain.Listing.Infrastructure;
using ShweEain.Location.Application;
using ShweEain.Location.Infrastructure;
using ShweEain.Reference.Application;
using ShweEain.Reference.Infrastructure;
using ShweEain.Search.Infrastructure;

// Usage:
//   dotnet run --project src/Services/Core/ShweEain.Core.Tools -- migrate
//   dotnet run --project src/Services/Core/ShweEain.Core.Tools -- import-location data/seed/location/synthetic-location-v1.json
//   dotnet run --project src/Services/Core/ShweEain.Core.Tools -- publish-location   (writes all location records to the outbox once, for search)
//   dotnet run --project src/Services/Core/ShweEain.Core.Tools -- import-reference data/seed/reference/reference-v1.json
//   dotnet run --project src/Services/Core/ShweEain.Core.Tools -- seed-listings   (synthetic, local development only)
// Environment defaults to Development (local stack); set DOTNET_ENVIRONMENT for others.
// Exit codes: 0 success, 1 invalid dataset, 2 usage or configuration error, 3 database or file error.

var settings = new HostApplicationBuilderSettings
{
    Args = args,
    EnvironmentName = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") ?? Environments.Development,
    ApplicationName = typeof(Program).Assembly.GetName().Name,
};
var builder = Host.CreateApplicationBuilder(settings);
builder.AddPostgres();
builder.AddLocationModule();
builder.AddReferenceModule();
builder.AddListingModule();
// Ops tool: it also migrates the Search service's schema (one migrator role for all schemas, DATABASE_DESIGN.md §1).
builder.AddSearchDatabase();
using var host = builder.Build();

var command = args.FirstOrDefault();
using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancellation.Cancel(); };

try
{
    switch (command)
    {
        case "migrate":
            // Without the owner role, tables would belong to the migrator and the runtime grants would not apply.
            if (string.IsNullOrEmpty(host.Services.GetRequiredService<IOptions<PostgresOptions>>().Value.SessionRole))
            {
                Console.Error.WriteLine("Postgres:SessionRole must name the schema owner role (shweeain_owner) for migrations.");
                return 2;
            }

            await host.Services.MigrateLocationDatabaseAsync(cancellation.Token).ConfigureAwait(false);
            await host.Services.MigrateReferenceDatabaseAsync(cancellation.Token).ConfigureAwait(false);
            await host.Services.MigrateListingDatabaseAsync(cancellation.Token).ConfigureAwait(false);
            await host.Services.MigrateSearchDatabaseAsync(cancellation.Token).ConfigureAwait(false);
            Console.WriteLine("Location, reference, listing and search schemas are up to date.");
            return 0;

        case "import-location" when args.Length == 2:
            var (dataset, checksum) = await LocationDatasetFile.ReadAsync(args[1], cancellation.Token).ConfigureAwait(false);
            await using (var scope = host.Services.CreateAsyncScope())
            {
                var importer = scope.ServiceProvider.GetRequiredService<ILocationDatasetImporter>();
                var result = await importer.ImportAsync(dataset, checksum, cancellation.Token).ConfigureAwait(false);
                Console.WriteLine($"{result.Dataset} v{result.Version}: {result.Status} (sha256 {result.Checksum[..12]}…)");
                Console.WriteLine($"  countries        {Format(result.Countries)}");
                Console.WriteLine($"  areas            {Format(result.Areas)}");
                Console.WriteLine($"  transit lines    {Format(result.TransitLines)}");
                Console.WriteLine($"  transit stations {Format(result.TransitStations)}");
                Console.WriteLine($"  postal addresses {Format(result.PostalAddresses)}");
            }

            return 0;

        case "publish-location" when args.Length == 1:
            await using (var scope = host.Services.CreateAsyncScope())
            {
                var written = await scope.ServiceProvider.GetRequiredService<ILocationEventPublisher>().RepublishAllAsync(cancellation.Token).ConfigureAwait(false);
                Console.WriteLine(written == 0 ? "No location dataset imported yet; nothing to publish." : $"Wrote {written} location events to the outbox (Core.Api publishes them).");
            }

            return 0;

        case "import-reference" when args.Length == 2:
            var (reference, referenceChecksum) = await ReferenceDatasetFile.ReadAsync(args[1], cancellation.Token).ConfigureAwait(false);
            await using (var scope = host.Services.CreateAsyncScope())
            {
                var importer = scope.ServiceProvider.GetRequiredService<IReferenceDatasetImporter>();
                var result = await importer.ImportAsync(reference, referenceChecksum, cancellation.Token).ConfigureAwait(false);
                Console.WriteLine($"{result.Dataset} v{result.Version}: {result.Status} (sha256 {result.Checksum[..12]}…)");
                Console.WriteLine($"  amenity categories {Counts(result.AmenityCategories.Added, result.AmenityCategories.Updated, result.AmenityCategories.Unchanged)}");
                Console.WriteLine($"  amenities          {Counts(result.Amenities.Added, result.Amenities.Updated, result.Amenities.Unchanged)}");
                Console.WriteLine($"  regulatory rules   {Counts(result.RegulatoryRules.Added, result.RegulatoryRules.Updated, result.RegulatoryRules.Unchanged)}");
            }

            return 0;

        case "seed-listings" when args.Length == 1:
            // Synthetic listings go through the real service (outbox included): refuse anything but a local database,
            // whatever the environment says, because the environment defaults to Development (K-26).
            var postgresHost = host.Services.GetRequiredService<IOptions<PostgresOptions>>().Value.Host;
            if (!host.Services.GetRequiredService<IHostEnvironment>().IsDevelopment()
                || postgresHost is not ("localhost" or "127.0.0.1" or "::1"))
            {
                Console.Error.WriteLine("seed-listings writes synthetic data and runs only in Development against a local database (localhost).");
                return 2;
            }

            var (published, alreadySeeded) = await ListingSeed.RunAsync(host.Services, DateOnly.FromDateTime(DateTime.UtcNow), cancellation.Token).ConfigureAwait(false);
            Console.WriteLine(alreadySeeded ? "Synthetic listings already exist; nothing was written." : $"Published {published} synthetic listings.");
            return 0;

        default:
            Console.Error.WriteLine("Usage: ShweEain.Core.Tools migrate | import-location <dataset.json> | publish-location | import-reference <dataset.json> | seed-listings");
            return 2;
    }
}
catch (DatasetValidationException ex)
{
    Console.Error.WriteLine("Dataset rejected; nothing was written:");
    foreach (var error in ex.Errors)
    {
        Console.Error.WriteLine($"  - {Printable(error)}");
    }

    return 1;
}
catch (ReferenceDatasetValidationException ex)
{
    Console.Error.WriteLine("Dataset rejected; nothing was written:");
    foreach (var error in ex.Errors)
    {
        Console.Error.WriteLine($"  - {Printable(error)}");
    }

    return 1;
}
catch (ListingDomainException ex)
{
    Console.Error.WriteLine($"{command} failed ({ex.Code}): {Printable(ex.Message)}");
    return 3;
}
catch (Exception ex) when (ex is DbUpdateException or NpgsqlException or IOException or UnauthorizedAccessException)
{
    // The transaction was rolled back; report the cause without a stack trace.
    Console.Error.WriteLine($"{command} failed; nothing was written: {Printable((ex.InnerException ?? ex).Message)}");
    return 3;
}

static string Format(ImportCounts c) => Counts(c.Added, c.Updated, c.Unchanged);

static string Counts(int added, int updated, int unchanged) => $"added {added}, updated {updated}, unchanged {unchanged}";

// Dataset values are echoed in messages: drop control characters so a file cannot inject terminal escape sequences.
static string Printable(string text) => string.Concat(text.Where(c => !char.IsControl(c)));
