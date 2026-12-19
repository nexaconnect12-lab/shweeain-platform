using Microsoft.Extensions.DependencyInjection.Extensions;
using ShweEain.BuildingBlocks.Hosting;
using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.BuildingBlocks.Infrastructure;
using ShweEain.Core.Api.Listings;
using ShweEain.Core.Api.Location;
using ShweEain.Core.Api.Profile;
using ShweEain.Listing.Infrastructure;
using ShweEain.Location.Infrastructure;
using ShweEain.Profile.Application;
using ShweEain.Profile.Infrastructure;
using ShweEain.Reference.Infrastructure;

// Core.Api hosts the transactional bounded-context modules (BOUNDED_CONTEXTS.md §2).
var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults("shweeain-core-api");
builder.AddShweEainAuthentication();
builder.AddPostgres();
builder.AddRabbitMq();
builder.AddLocationModule();
builder.AddReferenceModule();
builder.AddListingModule();
builder.AddProfileModule();
builder.AddProfileRateLimits();
builder.AddListingOutboxRelay();
builder.AddLocationOutboxRelay();
builder.AddProfileOutboxRelay();

// Profile reaches the Listing module through its application API, in-process (ADR-0011).
builder.Services.AddScoped<IListingAdvertiserLookup, ListingAdvertiserLookup>();
builder.Services.AddScoped<IAccountClosureParticipant, ListingAccountClosure>();

// Listing reads advertiser standing and public advertiser details from Profile the same way (Phase 12).
builder.Services.Replace(ServiceDescriptor.Scoped<ShweEain.Listing.Application.IAdvertiserDirectory, ProfileAdvertiserDirectory>());

var app = builder.Build();

app.UseServiceDefaults();
app.UseShweEainAuthentication();
app.UseRateLimiter();
app.MapLocationEndpoints();
app.MapListingEndpoints();
app.MapProfileEndpoints();
app.MapAdvertiserEndpoints();

await app.RunAsync().ConfigureAwait(false);
