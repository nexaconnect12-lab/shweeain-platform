using ShweEain.BuildingBlocks.Hosting;
using ShweEain.BuildingBlocks.Infrastructure;

// Core.Api hosts the transactional bounded-context modules (BOUNDED_CONTEXTS.md §2).
// Phase 03 provides only the host: service defaults and readiness for its dependencies.
var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults("shweeain-core-api");
builder.AddPostgres();
builder.AddRabbitMq();

var app = builder.Build();

app.UseServiceDefaults();

await app.RunAsync().ConfigureAwait(false);
