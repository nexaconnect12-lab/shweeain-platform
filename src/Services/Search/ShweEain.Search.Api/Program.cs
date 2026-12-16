using ShweEain.BuildingBlocks.Hosting;
using ShweEain.BuildingBlocks.Infrastructure;

// Search.Api serves the search read model (SEARCH_ENGINE_DESIGN.md). It needs PostgreSQL (read model)
// and Redis (count cache, visibility hints). Phase 03 provides only the host and readiness checks.
var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults("shweeain-search-api");
builder.AddPostgres();
builder.AddRedis();

var app = builder.Build();

app.UseServiceDefaults();

await app.RunAsync().ConfigureAwait(false);
