using Microsoft.AspNetCore.Http.HttpResults;
using ShweEain.Core.Api.Media;
using ShweEain.BuildingBlocks.Hosting.Security;
using Microsoft.Extensions.Options;
using ShweEain.Core.Api.Admin;
using ShweEain.Listing.Application;
using ShweEain.Reference.Application;

namespace ShweEain.Core.Api.Listings;

/// <summary>
/// Public listing endpoint (API_DESIGN.md §6, Phase 06 scope: read only). <c>GET /listings/v1/listings/{id}</c> returns
/// an active listing; drafts, listings under review, rejected and paused listings are 404 (they were never or are not
/// now public); rented, expired, archived and removed listings are 410 so links and search engines drop them
/// (FR-LST-13); of an ad that expired or was rented, the 410 also says the area. Write endpoints arrive with authentication (Phase 11/13). Phase 14 counts a view for every listing
/// answered (not the advertiser's own, when they send their token) and offers <c>POST …/{id}/shares</c> for share taps;
/// only the listing, the day and the counts are kept.
/// </summary>
internal static class ListingEndpoints
{
    public static IEndpointRouteBuilder MapListingEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/listings/v1").WithTags("Listings");
        group.MapGet("/listings/{id:guid}", GetListingAsync).WithName("GetListing").RequireRateLimiting(DraftEndpoints.DetailPolicy);
        group.MapPost("/listings/{id:guid}/shares", ShareAsync).WithName("CountListingShare").RequireRateLimiting(DraftEndpoints.SharePolicy);
        // Reference data: not personal, the same for everyone, answered from memory.
        group.MapGet("/amenities", AmenitiesAsync).WithName("ListAmenities");
        group.MapGet("/limits", (ListingOptions options, IOptions<AdRuleOptions> rules, HttpContext http) =>
        {
            http.Response.Headers.CacheControl = $"public, max-age={rules.Value.RefreshSeconds}";
            return TypedResults.Ok(new ListingLimitsResponse(options.MaxPhotos));
        }).WithName("GetListingLimits");
        return app;
    }

    /// <summary>The amenities ads can name, by group. Hidden ones (<c>active: false</c>) are for ads that still carry them.</summary>
    private static async Task<Ok<AmenityListResponse>> AmenitiesAsync(IReferenceData reference, ReferenceOptions options, HttpContext http, CancellationToken cancellationToken)
    {
        var catalog = await reference.GetAmenityCatalogAsync(cancellationToken).ConfigureAwait(false);
        http.Response.Headers.CacheControl = $"public, max-age={options.CacheSeconds}";
        return TypedResults.Ok(new AmenityListResponse([.. catalog.Select(c => new AmenityGroupResponse(
            c.Key, c.Name, [.. c.Amenities.Select(a => new AmenityResponse(a.Id, a.Name, a.IsActive))]))]));
    }

    private static async Task<Results<Ok<PublicListingResponse>, ProblemHttpResult>> GetListingAsync(
        Guid id, ListingService listings, ListingStatsRecorder stats, ICurrentUser user, HttpContext http, CancellationToken cancellationToken)
    {
        var result = await listings.GetPublicListingAsync(id, cancellationToken).ConfigureAwait(false);
        if (result.Listing is { } found && found.Snapshot.AdvertiserId != user.Id)
        {
            stats.RecordView(id, ClientKey(http.Connection.RemoteIpAddress));
        }

        return result.Outcome switch
        {
            PublicListingOutcome.Found => TypedResults.Ok(PublicListingResponse.From(result.Listing!)),
            PublicListingOutcome.Gone => Problem(StatusCodes.Status410Gone, "listing.no_longer_available", "This listing is no longer available.", result.AreaId),
            _ => Problem(StatusCodes.Status404NotFound, "listing.not_found", "Listing not found."),
        };
    }

    /// <summary>A share tap in the app or on the website (statistics only): 204 for an active listing, else 404.</summary>
    private static async Task<Results<NoContent, ProblemHttpResult>> ShareAsync(Guid id, ListingService listings, ListingStatsRecorder stats, CancellationToken cancellationToken)
    {
        if (!await listings.IsPubliclyActiveAsync(id, cancellationToken).ConfigureAwait(false))
        {
            return Problem(StatusCodes.Status404NotFound, "listing.not_found", "Listing not found.");
        }

        stats.RecordShare(id);
        return TypedResults.NoContent();
    }

    /// <summary>
    /// The caller for the per-client view limit: the IPv4 address, or the /64 prefix of an IPv6 address (one home or
    /// device network). Kept in memory for a minute only. Behind a proxy this is the proxy unless
    /// <c>Proxy:TrustedNetworks</c> is set; the website names its visitors the same way (K-85).
    /// </summary>
    internal static string? ClientKey(System.Net.IPAddress? address)
    {
        if (address is null)
        {
            return null;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetworkV6)
        {
            return address.ToString();
        }

        var bytes = address.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return new System.Net.IPAddress(bytes).ToString();
    }

    private static ProblemHttpResult Problem(int status, string code, string title, int? areaId = null)
    {
        var extensions = new Dictionary<string, object?> { ["code"] = code };
        if (areaId is not null)
        {
            extensions["areaId"] = areaId;
        }

        return TypedResults.Problem(statusCode: status, title: title, extensions: extensions);
    }
}

internal sealed record TextResponse(string? My, string? En);

/// <summary>A photo in display order (the first is the cover), with relative URLs of its sizes (Phase 13).</summary>
internal sealed record ListingPhotoResponse(Guid Id, PhotoUrls Urls);

/// <summary>
/// The advertiser as tenants see it (Phase 12): type, an agent's CEA number with <c>ceaNumberStatus: declared</c>
/// (format-checked only, not checked against the CEA register, K-76) and the "contact verified" badge. <c>contacts</c> are the kinds
/// (never the values) that signed-in people can open. No ID or name.
/// </summary>
internal sealed record ListingAdvertiserResponse(string Type, string? CeaNumber, string? CeaNumberStatus, bool ContactVerified, IReadOnlyList<string> Contacts)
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
        info.ContactVerified,
        info.Contacts);
}

internal sealed record PriceResponse(decimal Amount, string Currency, string Basis, string Period);

internal sealed record AmountTermsResponse(string Status, decimal? Amount);

internal sealed record DepositResponse(string Status, decimal? Amount, decimal? Months);

internal sealed record OccupancyResponse(int? Max, int? Current, int? Available);

internal sealed record LeaseResponse(DateOnly AvailableFrom, int? MinMonths, int? MaxMonths);

internal sealed record HouseRulesResponse(string Cooking, string Smoking, string Visitors, string Pets, string ForGender, string Couples, string Aircon);

/// <summary>
/// Street and building name only: block, postal code and the map point are not public (K-70, T-46). Of a landed house,
/// a shophouse or another kind of home both are null and <c>town</c> is given, when known (K-33).
/// </summary>
internal sealed record AddressResponse(string? Street, string? Building, TextResponse? Town);

internal sealed record RoomResponse(string RoomType, string BathroomType, string BedType, string Furnishing, int? MaxOccupancy);

/// <summary>
/// Public projection. Unknown values are <c>null</c> (never 0 or false); <c>advertiser</c> is null when the advertiser has no profile. It carries no advertiser ID, contact details,
/// unit number, moderation data, block, postal code or map point: the address is the street and building name only
/// (data minimisation, K-70; the website indexes this page). The nearest MRT comes from search results.
/// </summary>
internal sealed record PublicListingResponse(
    Guid Id,
    long Number,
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
    IReadOnlyList<string> ContactChannels,
    ListingAdvertiserResponse? Advertiser,
    IReadOnlyList<ListingPhotoResponse> Photos,
    DateTimeOffset? PublishedAt,
    DateTimeOffset? RepostedAt,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset? AvailabilityConfirmedAt,
    int? Views,
    string FloorLevel)
{
    public static PublicListingResponse From(PublicListingView view)
    {
        var s = view.Snapshot;
        return new PublicListingResponse(
            s.ListingId,
            view.Number,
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
            new HouseRulesResponse(s.CookingPolicy, s.SmokingPolicy, s.VisitorPolicy, s.PetPolicy, s.ForGender ?? "unknown", s.Couples ?? "unknown", s.Aircon ?? "unknown"),
            s.AmenityIds,
            new AddressResponse(view.Street, view.Building, view.Town is { } town ? new TextResponse(town.My, town.En) : null),
            view.ContactChannels,
            view.Advertiser is { } a ? ListingAdvertiserResponse.From(a) : null,
            [.. view.PhotoIds.Select(id => new ListingPhotoResponse(id, MediaEndpoints.Urls(id)))],
            s.PublishedAt,
            s.RepostedAt,
            s.ExpiresAt,
            s.AvailabilityConfirmedAt,
            view.Views,
            s.Floor ?? "unknown");
    }
}

internal sealed record AmenityResponse(int Id, ReferenceNameDto Name, bool Active);

internal sealed record AmenityGroupResponse(string Key, ReferenceNameDto Name, IReadOnlyList<AmenityResponse> Amenities);

/// <summary>Limits the app shows before the server would refuse (an administrator can change them, ADR-0023).</summary>
internal sealed record ListingLimitsResponse(int MaxPhotos);

internal sealed record AmenityListResponse(IReadOnlyList<AmenityGroupResponse> Groups);
