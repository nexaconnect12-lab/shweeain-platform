using ShweEain.BuildingBlocks.Hosting;
using ShweEain.BuildingBlocks.Infrastructure;
using ShweEain.Search.Api.Listings;
using ShweEain.Search.Infrastructure;

// Search.Api serves the search read model (SEARCH_ENGINE_DESIGN.md, SEARCH_FILTER_SPECIFICATION.md). It reads
// PostgreSQL as shweeain_search; Search.Indexer fills the read model. Redis (count cache) is wired for Phase 09.
var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults("shweeain-search-api");
builder.AddPostgres();
builder.AddRedis();
builder.AddSearchQueries();
builder.Services.AddSearchRateLimits();

var app = builder.Build();

app.UseServiceDefaults();
app.UseRateLimiter();
app.MapSearchEndpoints();
app.MapTransitEndpoints();

await app.RunAsync().ConfigureAwait(false);
