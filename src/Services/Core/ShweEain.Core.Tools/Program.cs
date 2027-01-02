using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using ShweEain.BuildingBlocks.Infrastructure;
using ShweEain.BuildingBlocks.Infrastructure.Messaging;
using ShweEain.Core.Tools;
using ShweEain.Listing.Domain;
using ShweEain.Listing.Infrastructure;
using ShweEain.Listing.Infrastructure.Persistence;
using ShweEain.Location.Application;
using ShweEain.Location.Infrastructure;
using ShweEain.Location.Infrastructure.Persistence;
using ShweEain.Media.Infrastructure;
using ShweEain.Wanted.Infrastructure;
using ShweEain.Notification.Infrastructure;
using ShweEain.Messaging.Infrastructure;
using ShweEain.Admin.Infrastructure;
using ShweEain.Ai.Infrastructure;
using ShweEain.Profile.Application;
using ShweEain.Profile.Infrastructure;
using ShweEain.Profile.Infrastructure.Persistence;
using ShweEain.Reference.Application;
using ShweEain.Reference.Infrastructure;
using ShweEain.Search.Infrastructure;

// Usage:
//   dotnet run --project src/Services/Core/ShweEain.Core.Tools -- migrate
//   dotnet run --project src/Services/Core/ShweEain.Core.Tools -- import-location data/seed/location/synthetic-location-v1.json [--overwrite-edits]   (replace changes made in the admin portal)
//   dotnet run --project src/Services/Core/ShweEain.Core.Tools -- publish-location   (writes all location records to the outbox once, for search)
//   dotnet run --project src/Services/Core/ShweEain.Core.Tools -- publish-profile-blocks   (writes every user's block list to the outbox once, for a new or restored search database)
//   dotnet run --project src/Services/Core/ShweEain.Core.Tools -- import-reference data/seed/reference/reference-v3.json [--overwrite-edits]
//   dotnet run --project src/Services/Core/ShweEain.Core.Tools -- seed-listings   (synthetic, local development only)
//   dotnet run --project src/Services/Core/ShweEain.Core.Tools -- reconcile-search [--fix]   (compare listings with the search index; --fix repairs through events)
//   dotnet run --project src/Services/Core/ShweEain.Core.Tools -- rebuild-search-index --confirm <database>@<host>   (rewrites the whole read model in place through events)
//   dotnet run --project src/Services/Core/ShweEain.Core.Tools -- outbox-unpark listing|location|profile   (relay retries rows the broker refused)
//   dotnet run --project src/Services/Core/ShweEain.Core.Tools -- outbox-replay --since <UTC time>   (send events published since then again, after a restore)
//   photos-export > photos.tar | photos-import < photos.tar | photos-verify [--delete-orphans]   (used by scripts/backup, docs/operations/DISASTER_RECOVERY.md)
//   unit-numbers-verify   (after a restore: can the key ring decrypt every stored unit number? shows only counts)
// The search and outbox commands print their target database and write an audit log line before they change anything.
// Environment defaults to Development (local stack); set DOTNET_ENVIRONMENT for others.
// Exit codes: 0 success, 1 invalid dataset, 2 usage or configuration error, 3 database or file error,
// 4 reconcile-search (without --fix) found the index ahead of a listing (a forged or replayed event, THREAT_MODEL T-26),
// 5 photos-verify found photos missing or damaged, 6 unit-numbers-verify found numbers the key ring cannot decrypt.

var settings = new HostApplicationBuilderSettings
{
    Args = args,
    EnvironmentName = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") ?? Environments.Development,
    ApplicationName = typeof(Program).Assembly.GetName().Name,
    // The settings files lie beside the program, wherever it is started from.
    ContentRootPath = AppContext.BaseDirectory,
};
var builder = Host.CreateApplicationBuilder(settings);
builder.AddPostgres();
builder.AddLocationModule();
builder.AddReferenceModule();
builder.AddListingModule();
builder.AddMediaModule();
builder.AddMediaBackup();
builder.AddWantedDatabase();
builder.AddNotificationDatabase();
builder.AddMessagingDatabase();
builder.AddAiDatabase();
builder.AddAdminDatabase();
builder.AddProfileDatabase();
builder.AddProfileMaintenance();
// Ops tool: it also migrates the Search service's schema (one migrator role for all schemas, DATABASE_DESIGN.md §1).
builder.AddSearchDatabase();
builder.AddSearchMaintenance();
if (args.FirstOrDefault() == "photos-export")
{
    // Standard output is the archive: every log line goes to standard error.
    builder.Services.Configure<Microsoft.Extensions.Logging.Console.ConsoleLoggerOptions>(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
}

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
            await host.Services.MigrateProfileDatabaseAsync(cancellation.Token).ConfigureAwait(false);
            await host.Services.MigrateMediaDatabaseAsync(cancellation.Token).ConfigureAwait(false);
            await host.Services.MigrateWantedDatabaseAsync(cancellation.Token).ConfigureAwait(false);
            await host.Services.MigrateNotificationDatabaseAsync(cancellation.Token).ConfigureAwait(false);
            await host.Services.MigrateMessagingDatabaseAsync(cancellation.Token).ConfigureAwait(false);
            await host.Services.MigrateAdminDatabaseAsync(cancellation.Token).ConfigureAwait(false);
            await host.Services.MigrateAiDatabaseAsync(cancellation.Token).ConfigureAwait(false);
            await host.Services.MigrateSearchDatabaseAsync(cancellation.Token).ConfigureAwait(false);
            Console.WriteLine("Location, reference, listing, profile, media, wanted, notification, messaging, admin, AI and search schemas are up to date.");
            return 0;

        case "import-location" when args.Length == 2 || (args.Length == 3 && args[2] == "--overwrite-edits"):
            var (dataset, checksum) = await LocationDatasetFile.ReadAsync(args[1], cancellation.Token).ConfigureAwait(false);
            await using (var scope = host.Services.CreateAsyncScope())
            {
                var importer = scope.ServiceProvider.GetRequiredService<ILocationDatasetImporter>();
                var result = await importer.ImportAsync(dataset, checksum, args.Length == 3, cancellation.Token).ConfigureAwait(false);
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

        case "publish-profile-blocks" when args.Length == 1:
            Audit("publish-profile-blocks");
            await using (var scope = host.Services.CreateAsyncScope())
            {
                var written = await scope.ServiceProvider.GetRequiredService<ProfileBlockRepublisher>().RepublishAllAsync(500, cancellation.Token).ConfigureAwait(false);
                Console.WriteLine($"Wrote {written} profile block lists to the outbox (Core.Api publishes them).");
            }

            return 0;

        case "import-reference" when args.Length == 2 || (args.Length == 3 && args[2] == "--overwrite-edits"):
            var (reference, referenceChecksum) = await ReferenceDatasetFile.ReadAsync(args[1], cancellation.Token).ConfigureAwait(false);
            await using (var scope = host.Services.CreateAsyncScope())
            {
                var importer = scope.ServiceProvider.GetRequiredService<IReferenceDatasetImporter>();
                var result = await importer.ImportAsync(reference, referenceChecksum, args.Length == 3, cancellation.Token).ConfigureAwait(false);
                Console.WriteLine($"{result.Dataset} v{result.Version}: {result.Status} (sha256 {result.Checksum[..12]}…)");
                Console.WriteLine($"  amenity categories {Counts(result.AmenityCategories.Added, result.AmenityCategories.Updated, result.AmenityCategories.Unchanged)}");
                Console.WriteLine($"  amenities          {Counts(result.Amenities.Added, result.Amenities.Updated, result.Amenities.Unchanged)}");
                Console.WriteLine($"  regulatory rules   {Counts(result.RegulatoryRules.Added, result.RegulatoryRules.Updated, result.RegulatoryRules.Unchanged)}");
                var lifestyle = result.LifestyleOptions ?? ReferenceImportCounts.None;
                Console.WriteLine($"  lifestyle options  {Counts(lifestyle.Added, lifestyle.Updated, lifestyle.Unchanged)}");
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

        case "reconcile-search" when args.Length == 1 || (args.Length == 2 && args[1] == "--fix"):
            var fix = args.Length == 2;
            Audit(fix ? "reconcile-search --fix" : "reconcile-search");
            var reconciled = await SearchOperations.ReconcileAsync(host.Services, fix, cancellation.Token).ConfigureAwait(false);
            var plan = reconciled.Plan;
            Console.WriteLine($"Listings {plan.SourceCount}, index entries {plan.IndexCount}: {plan.Republish.Count} behind, {plan.Rewind.Count} in a different state ({plan.Ahead.Count} of them ahead of the source), {plan.Orphans.Count} orphans.");
            foreach (var id in plan.Ahead.Take(20))
            {
                Console.WriteLine($"  ahead: {id} (index newer than the listing: a forged or replayed event; --fix rewinds and republishes it)");
            }

            if (!fix)
            {
                Console.WriteLine("Nothing changed; run with --fix to repair.");
                return plan.Ahead.Count > 0 ? 4 : 0;
            }

            Console.WriteLine($"Republished {reconciled.Republished.Written} listings ({reconciled.Republished.Skipped} skipped; Core.Api publishes them) and hid {reconciled.OrphansHidden} orphan rows.");
            return 0;

        case "rebuild-search-index" when args.Length == 3 && args[1] == "--confirm":
            if (!string.Equals(args[2], Target(), StringComparison.Ordinal))
            {
                Console.Error.WriteLine($"Refused: the target is {Target()}. Repeat it after --confirm to rebuild its search index.");
                return 2;
            }

            Audit("rebuild-search-index");
            var rebuilt = await SearchOperations.RebuildAsync(host.Services, cancellation.Token).ConfigureAwait(false);
            Console.WriteLine($"Wrote {rebuilt.LocationEvents} location events and {rebuilt.ListingsRepublished} listing events to the outboxes ({rebuilt.ListingsSkipped} skipped) and hid {rebuilt.OrphansHidden} orphan rows. Search keeps serving the current rows; each is rewritten as the indexer catches up.");
            return 0;

        case "outbox-unpark" when args.Length == 2 && args[1] is "listing" or "location" or "profile":
            Audit("outbox-unpark " + args[1]);
            await using (var scope = host.Services.CreateAsyncScope())
            {
                var released = args[1] switch
                {
                    "listing" => await OutboxMaintenance.UnparkAsync(scope.ServiceProvider.GetRequiredService<ListingDbContext>(), ListingModule.Outbox, 1, cancellation.Token).ConfigureAwait(false),
                    "location" => await OutboxMaintenance.UnparkAsync(scope.ServiceProvider.GetRequiredService<LocationDbContext>(), LocationModule.Outbox, 1, cancellation.Token).ConfigureAwait(false),
                    _ => await OutboxMaintenance.UnparkAsync(scope.ServiceProvider.GetRequiredService<ProfileDbContext>(), ProfileModule.Outbox, 1, cancellation.Token).ConfigureAwait(false),
                };
                Console.WriteLine($"Released {released} {args[1]} outbox rows for the relay to retry.");
            }

            return 0;

        case "outbox-replay" when args.Length == 3 && args[1] == "--since":
            if (!DateTimeOffset.TryParse(args[2], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var since) || since > DateTimeOffset.UtcNow)
            {
                Console.Error.WriteLine("--since needs a past time in UTC, for example 2026-12-24T01:30:00Z.");
                return 2;
            }

            Audit($"outbox-replay --since {since:O}");
            await using (var scope = host.Services.CreateAsyncScope())
            {
                foreach (var (name, replayed) in await RecoveryOperations.ReplayAsync(scope.ServiceProvider, since, cancellation.Token).ConfigureAwait(false))
                {
                    Console.WriteLine($"  {name,-10} {replayed} events to send again");
                }
            }

            return 0;

        case "photos-export" when args.Length == 1:
            await using (var scope = host.Services.CreateAsyncScope())
            {
                var output = Console.OpenStandardOutput();
                await using (output.ConfigureAwait(false))
                {
                    var exported = await scope.ServiceProvider.GetRequiredService<MediaBackup>().ExportAsync(output, cancellation.Token).ConfigureAwait(false);
                    Console.Error.WriteLine($"Exported {exported.Copied} photo files; {exported.Missing} missing in storage.");
                }
            }

            return 0;

        case "photos-import" when args.Length == 1:
            Audit("photos-import");
            await using (var scope = host.Services.CreateAsyncScope())
            {
                var input = Console.OpenStandardInput();
                await using (input.ConfigureAwait(false))
                {
                    var imported = await scope.ServiceProvider.GetRequiredService<MediaBackup>().ImportAsync(input, cancellation.Token).ConfigureAwait(false);
                    Console.WriteLine($"Stored {imported.Copied} photo files; {imported.Missing} not in the archive, {imported.Skipped} archive entries unknown to the database.");
                }
            }

            return 0;

        case "photos-verify" when args.Length == 1 || (args.Length == 2 && args[1] == "--delete-orphans"):
            Audit(args.Length == 2 ? "photos-verify --delete-orphans" : "photos-verify");
            await using (var scope = host.Services.CreateAsyncScope())
            {
                var backup = scope.ServiceProvider.GetRequiredService<MediaBackup>();
                var verified = await backup.VerifyAsync(DateTimeOffset.UtcNow, cancellation.Token).ConfigureAwait(false);
                Console.WriteLine($"Photo files expected {verified.Expected}: {verified.Missing.Count} missing, {verified.WrongSize.Count} with the wrong size; {verified.Orphans.Count} stored without a database row.");
                foreach (var key in verified.Missing.Concat(verified.WrongSize).Take(20))
                {
                    Console.WriteLine($"  {key}");
                }

                if (args.Length == 2)
                {
                    Console.WriteLine($"Deleted {await backup.DeleteOrphansAsync(verified.Orphans, cancellation.Token).ConfigureAwait(false)} files without a database row.");
                }

                return verified.Complete ? 0 : 5;
            }

        case "unit-numbers-verify" when args.Length == 1:
            await using (var scope = host.Services.CreateAsyncScope())
            {
                var (stored, unreadable) = await RecoveryOperations.VerifyUnitNumbersAsync(scope.ServiceProvider, cancellation.Token).ConfigureAwait(false);
                Console.WriteLine($"Encrypted unit numbers {stored}: {unreadable} cannot be read with this key ring.");
                return unreadable == 0 ? 0 : 6;
            }

        default:
            Console.Error.WriteLine("Usage: ShweEain.Core.Tools migrate | import-location <dataset.json> | publish-location | publish-profile-blocks | import-reference <dataset.json> | seed-listings | reconcile-search [--fix] | rebuild-search-index --confirm <database>@<host> | outbox-unpark listing|location|profile | outbox-replay --since <UTC time> | photos-export | photos-import | photos-verify [--delete-orphans] | unit-numbers-verify");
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
catch (ShweEain.Media.Application.MediaStorageUnavailableException ex)
{
    Console.Error.WriteLine($"{command} failed: {Printable(ex.Message)}");
    return 3;
}
catch (Exception ex) when (command is "photos-import" && ex is InvalidDataException or EndOfStreamException)
{
    Console.Error.WriteLine($"{command} failed: the archive is damaged or incomplete ({Printable(ex.Message)}).");
    return 3;
}
catch (Exception ex) when (ex is DbUpdateException or NpgsqlException or IOException or UnauthorizedAccessException)
{
    // The transaction was rolled back; report the cause without a stack trace.
    Console.Error.WriteLine($"{command} failed; nothing was written: {Printable((ex.InnerException ?? ex).Message)}");
    return 3;
}

// "<database>@<host>" of the configured connection: printed before maintenance commands and required by the rebuild.
string Target()
{
    var postgres = host.Services.GetRequiredService<IOptions<PostgresOptions>>().Value;
    return $"{postgres.Database}@{postgres.Host}";
}

// Operator actions on shared data leave a log line (who, what, where) until the admin audit log exists (Phase 20, T-19).
void Audit(string action)
{
    Console.WriteLine($"Target: {Target()}");
    var log = LoggerMessage.Define<string, string, string, string>(LogLevel.Warning, new EventId(900, "OperatorCommand"), "Operator command {Action} by {User} on {Machine} against {Target}");
    log(host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("ShweEain.Core.Tools.Audit"), action, Environment.UserName, Environment.MachineName, Target(), null);
}

static string Format(ImportCounts c) => Counts(c.Added, c.Updated, c.Unchanged);

static string Counts(int added, int updated, int unchanged) => $"added {added}, updated {updated}, unchanged {unchanged}";

// Dataset values are echoed in messages: drop control characters so a file cannot inject terminal escape sequences.
static string Printable(string text) => string.Concat(text.Where(c => !char.IsControl(c)));
