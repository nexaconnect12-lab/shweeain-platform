using Microsoft.Extensions.DependencyInjection.Extensions;
using ShweEain.BuildingBlocks.Hosting;
using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.BuildingBlocks.Infrastructure;
using ShweEain.Core.Api.Listings;
using ShweEain.Core.Api.Location;
using ShweEain.Core.Api.Media;
using ShweEain.Core.Api.Profile;
using ShweEain.Listing.Infrastructure;
using ShweEain.Location.Infrastructure;
using ShweEain.Media.Application;
using ShweEain.Media.Infrastructure;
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
builder.AddMediaModule();
builder.AddProfileRateLimits();
builder.AddListingRateLimits();
builder.AddListingOutboxRelay();
builder.AddLocationOutboxRelay();
builder.AddProfileOutboxRelay();

// Profile reaches the Listing module through its application API, in-process (ADR-0011).
builder.Services.AddScoped<IListingAdvertiserLookup, ListingAdvertiserLookup>();
builder.Services.AddScoped<IAccountClosureParticipant, ListingAccountClosure>();
builder.Services.AddScoped<IAccountClosureParticipant, MediaAccountClosure>();

// Listing reads advertiser standing and public advertiser details from Profile the same way (Phase 12).
builder.Services.Replace(ServiceDescriptor.Scoped<ShweEain.Listing.Application.IAdvertiserDirectory, ProfileAdvertiserDirectory>());

// Listing and Media meet through ports (Phase 13): photo ownership and hashes one way, visibility and use the other.
builder.Services.Replace(ServiceDescriptor.Scoped<ShweEain.Listing.Application.IListingMediaDirectory, ListingMediaDirectory>());
builder.Services.Replace(ServiceDescriptor.Scoped<IMediaUsage, ListingMediaUsage>());

var app = builder.Build();

app.UseServiceDefaults();
app.UseShweEainAuthentication();
app.UseRateLimiter();
app.MapLocationEndpoints();
app.MapListingEndpoints();
app.MapDraftEndpoints();
app.MapMyListingEndpoints();
app.MapModerationEndpoints();
app.MapMediaEndpoints();
app.MapProfileEndpoints();
app.MapAdvertiserEndpoints();

await app.RunAsync().ConfigureAwait(false);
