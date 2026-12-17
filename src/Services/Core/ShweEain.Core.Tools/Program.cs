using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Npgsql;
using ShweEain.BuildingBlocks.Infrastructure;
using ShweEain.Location.Application;
using ShweEain.Location.Infrastructure;

// Usage:
//   dotnet run --project src/Services/Core/ShweEain.Core.Tools -- migrate
//   dotnet run --project src/Services/Core/ShweEain.Core.Tools -- import-location data/seed/location/synthetic-location-v1.json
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
            Console.WriteLine("Location schema is up to date.");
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

        default:
            Console.Error.WriteLine("Usage: ShweEain.Core.Tools migrate | import-location <dataset.json>");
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
catch (Exception ex) when (ex is DbUpdateException or NpgsqlException or IOException or UnauthorizedAccessException)
{
    // The transaction was rolled back; report the cause without a stack trace.
    Console.Error.WriteLine($"{command} failed; nothing was written: {Printable((ex.InnerException ?? ex).Message)}");
    return 3;
}

static string Format(ImportCounts c) => $"added {c.Added}, updated {c.Updated}, unchanged {c.Unchanged}";

// Dataset values are echoed in messages: drop control characters so a file cannot inject terminal escape sequences.
static string Printable(string text) => string.Concat(text.Where(c => !char.IsControl(c)));
