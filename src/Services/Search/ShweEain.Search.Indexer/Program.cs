using ShweEain.BuildingBlocks.Hosting;
using ShweEain.BuildingBlocks.Infrastructure;
using ShweEain.Search.Infrastructure;

// Search.Indexer keeps search.room_listing_index in step with listing events (ADR-0005, DOMAIN_EVENTS.md §5).
var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults("shweeain-search-indexer");
builder.AddPostgres();
builder.AddRabbitMq();
builder.AddSearchIndexer();

var app = builder.Build();

app.UseServiceDefaults();

await app.RunAsync().ConfigureAwait(false);
