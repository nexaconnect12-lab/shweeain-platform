using System.Globalization;
using ShweEain.BuildingBlocks.Hosting;
using ShweEain.BuildingBlocks.Infrastructure;
using ShweEain.Search.Infrastructure;

// Search.Indexer keeps search.room_listing_index in step with listing events (ADR-0005, DOMAIN_EVENTS.md §5).
// Operator command (runs instead of the consumer, then exits):
//   dotnet run --project src/Services/Search/ShweEain.Search.Indexer -- redrive <queue> [max]
//   moves up to max (default 1000) messages from <queue>.dlq back to <queue>, e.g. redrive search.indexer
var redrive = args.Length > 0 && args[0] == "redrive";
var builder = WebApplication.CreateBuilder(args);
if (redrive)
{
    builder.Configuration.AddInMemoryCollection([new("SearchIndexer:Enabled", "false")]);
}

builder.AddServiceDefaults("shweeain-search-indexer");
builder.AddPostgres();
builder.AddRabbitMq();
builder.AddSearchIndexer();

var app = builder.Build();

if (redrive)
{
    if (args.Length is < 2 or > 3 || (args.Length == 3 && !int.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out _)))
    {
        Console.Error.WriteLine("Usage: ShweEain.Search.Indexer redrive <queue> [max]");
        return 2;
    }

    var max = args.Length == 3 ? int.Parse(args[2], CultureInfo.InvariantCulture) : 1000;
    try
    {
        var moved = await SearchIndexerCommands.RedriveAsync(app.Services, args[1], max, CancellationToken.None).ConfigureAwait(false);
        Console.WriteLine($"Moved {moved} messages from {args[1]}.dlq to {args[1]}.");
        return 0;
    }
    catch (ArgumentException ex)
    {
        Console.Error.WriteLine(ex.Message);
        return 2;
    }
}

app.UseServiceDefaults();

await app.RunAsync().ConfigureAwait(false);
return 0;
