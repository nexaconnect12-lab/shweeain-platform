using ShweEain.BuildingBlocks.Hosting;
using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.BuildingBlocks.Infrastructure;
using ShweEain.Search.Api.Listings;
using ShweEain.Search.Infrastructure;

// Search.Api serves the search read model (SEARCH_ENGINE_DESIGN.md, SEARCH_FILTER_SPECIFICATION.md). It connects as
// shweeain_search_api, which can only read the read model (K-35) and write saved rooms, saved searches and search counts; Search.Indexer
// fills the read model as shweeain_search. Counts and station suggestions are cached in
// process (SearchCaching.cs, Phase 09); Redis is wired for later shared state.
var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults("shweeain-search-api");
// Optional sign-in: anonymous search stays open; a valid token adds the caller's blocks (K-40).
builder.AddShweEainAuthentication();
builder.AddPostgres();
builder.AddRedis();
builder.AddSearchQueries();
builder.AddSearchAlerts();
builder.Services.AddSearchRateLimits();
builder.Services.AddSavedRateLimits();

var app = builder.Build();

app.UseServiceDefaults();
app.UseShweEainAuthentication();
app.UseRateLimiter();
app.MapSearchEndpoints();
app.MapTransitEndpoints();
app.MapSavedEndpoints();
app.MapInternalSavedEndpoints();
app.MapStatisticsEndpoints();

await app.RunAsync().ConfigureAwait(false);
