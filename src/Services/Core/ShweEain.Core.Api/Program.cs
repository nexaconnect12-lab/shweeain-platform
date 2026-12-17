using ShweEain.BuildingBlocks.Hosting;
using ShweEain.BuildingBlocks.Infrastructure;
using ShweEain.Core.Api.Listings;
using ShweEain.Core.Api.Location;
using ShweEain.Listing.Infrastructure;
using ShweEain.Location.Infrastructure;
using ShweEain.Reference.Infrastructure;

// Core.Api hosts the transactional bounded-context modules (BOUNDED_CONTEXTS.md §2).
var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults("shweeain-core-api");
builder.AddPostgres();
builder.AddRabbitMq();
builder.AddLocationModule();
builder.AddReferenceModule();
builder.AddListingModule();
builder.AddListingOutboxRelay();
builder.AddLocationOutboxRelay();

var app = builder.Build();

app.UseServiceDefaults();
app.MapLocationEndpoints();
app.MapListingEndpoints();

await app.RunAsync().ConfigureAwait(false);
