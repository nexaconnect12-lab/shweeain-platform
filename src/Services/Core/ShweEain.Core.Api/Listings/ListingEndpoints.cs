using Microsoft.AspNetCore.Http.HttpResults;
using ShweEain.Listing.Application;

namespace ShweEain.Core.Api.Listings;

/// <summary>
/// Public listing endpoint (API_DESIGN.md §6, Phase 06 scope: read only). <c>GET /listings/v1/listings/{id}</c> returns
/// an active listing; drafts, listings under review, rejected and paused listings are 404 (they were never or are not
/// now public); rented, expired, archived and removed listings are 410 so links and search engines drop them
/// (FR-LST-13). Write endpoints arrive with authentication (Phase 11/13).
/// </summary>
internal static class ListingEndpoints
{
    public static IEndpointRouteBuilder MapListingEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/listings/v1").WithTags("Listings");
        group.MapGet("/listings/{id:guid}", GetListingAsync).WithName("GetListing");
        return app;
    }

    private static async Task<Results<Ok<PublicListingResponse>, ProblemHttpResult>> GetListingAsync(
        Guid id, ListingService listings, CancellationToken cancellationToken)
    {
        var result = await listings.GetPublicListingAsync(id, cancellationToken).ConfigureAwait(false);
        return result.Outcome switch
        {
            PublicListingOutcome.Found => TypedResults.Ok(PublicListingResponse.From(result.Listing!)),
            PublicListingOutcome.Gone => Problem(StatusCodes.Status410Gone, "listing.no_longer_available", "This listing is no longer available."),
            _ => Problem(StatusCodes.Status404NotFound, "listing.not_found", "Listing not found."),
        };
    }

    private static ProblemHttpResult Problem(int status, string code, string title) =>
        TypedResults.Problem(statusCode: status, title: title, extensions: new Dictionary<string, object?> { ["code"] = code });
}

internal sealed record TextResponse(string? My, string? En);

/// <summary>
/// The advertiser as tenants see it (Phase 12): type, an agent's CEA number with <c>ceaNumberStatus: declared</c>
/// (format-checked only, not checked against the CEA register, K-76) and the "contact verified" badge. No ID or name.
/// </summary>
internal sealed record ListingAdvertiserResponse(string Type, string? CeaNumber, string? CeaNumberStatus, bool ContactVerified)
{
    public static ListingAdvertiserResponse From(PublicAdvertiserInfo info) => new(
        info.Type switch
        {
            ShweEain.Listing.Domain.AdvertiserType.Owner => "owner",
            ShweEain.Listing.Domain.AdvertiserType.AuthorisedTenant => "authorised_tenant",
            _ => "agent",
        },
        info.CeaNumber,
        info.CeaNumber is null ? null : "declared",
        info.ContactVerified);
}

internal sealed record PriceResponse(decimal Amount, string Currency, string Basis, string Period);

internal sealed record AmountTermsResponse(string Status, decimal? Amount);

internal sealed record DepositResponse(string Status, decimal? Amount, decimal? Months);

internal sealed record OccupancyResponse(int? Max, int? Current, int? Available);

internal sealed record LeaseResponse(DateOnly AvailableFrom, int? MinMonths, int? MaxMonths);

internal sealed record HouseRulesResponse(string Cooking, string Smoking, string Visitors, string Pets);

internal sealed record AddressResponse(string? Block, string Street, string? Building, string PostalCode);

internal sealed record LocationResponse(double Latitude, double Longitude, string Precision);

internal sealed record RoomResponse(string RoomType, string BathroomType, string BedType, string Furnishing, int? MaxOccupancy);

/// <summary>
/// Public projection. Unknown values are <c>null</c> (never 0 or false); <c>advertiser</c> is null when the advertiser has no profile. It carries no advertiser ID, contact details,
/// unit number or moderation data; the location is the block or building point (INV-10).
/// </summary>
internal sealed record PublicListingResponse(
    Guid Id,
    string CountryCode,
    string State,
    TextResponse Title,
    TextResponse Description,
    string PropertyType,
    string FlatType,
    decimal? FloorAreaSqm,
    string OwnerStaying,
    string Arrangement,
    IReadOnlyList<RoomResponse> Rooms,
    PriceResponse Price,
    DepositResponse Deposit,
    AmountTermsResponse AgentFee,
    AmountTermsResponse Utilities,
    OccupancyResponse Occupancy,
    LeaseResponse Lease,
    HouseRulesResponse HouseRules,
    IReadOnlyList<int> AmenityIds,
    AddressResponse Address,
    LocationResponse Location,
    IReadOnlyList<string> ContactChannels,
    ListingAdvertiserResponse? Advertiser,
    DateTimeOffset? PublishedAt,
    DateTimeOffset? RepostedAt,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset? AvailabilityConfirmedAt)
{
    public static PublicListingResponse From(PublicListingView view)
    {
        var s = view.Snapshot;
        return new PublicListingResponse(
            s.ListingId,
            s.CountryCode,
            s.State,
            new TextResponse(s.TitleMy, s.TitleEn),
            new TextResponse(view.DescriptionMy, view.DescriptionEn),
            s.PropertyType,
            s.FlatType,
            s.FloorAreaSqm,
            s.OwnerStaying,
            s.Arrangement,
            [.. s.Rooms.Select(r => new RoomResponse(r.RoomType, r.BathroomType, r.BedType, r.Furnishing, r.MaxOccupancy))],
            new PriceResponse(s.Price.Amount, s.Price.Currency, s.Price.Basis, s.Price.Period),
            new DepositResponse(s.DepositStatus, s.DepositAmount, s.DepositMonths),
            new AmountTermsResponse(s.AgentFeeStatus, s.AgentFeeAmount),
            new AmountTermsResponse(s.UtilitiesStatus, s.UtilitiesAmount),
            new OccupancyResponse(s.MaxOccupancy, s.CurrentOccupants, s.AvailableSpaces),
            new LeaseResponse(s.AvailableFrom, s.MinLeaseMonths, s.MaxLeaseMonths),
            new HouseRulesResponse(s.CookingPolicy, s.SmokingPolicy, s.VisitorPolicy, s.PetPolicy),
            s.AmenityIds,
            new AddressResponse(view.Block, view.Street, view.Building, view.PostalCode),
            new LocationResponse(s.Location.Latitude, s.Location.Longitude, "building"),
            view.ContactChannels,
            view.Advertiser is { } a ? ListingAdvertiserResponse.From(a) : null,
            s.PublishedAt,
            s.RepostedAt,
            s.ExpiresAt,
            s.AvailabilityConfirmedAt);
    }
}
