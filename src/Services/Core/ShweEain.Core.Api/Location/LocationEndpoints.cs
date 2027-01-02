using Microsoft.AspNetCore.Http.HttpResults;
using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.Location.Application;

namespace ShweEain.Core.Api.Location;

/// <summary>
/// Location endpoints (API_DESIGN.md §6): <c>GET /location/v1/countries/{code}</c> (public) and
/// <c>GET /location/v1/postal-codes/{code}</c> (signed-in members who can post, limited per member per minute and day,
/// so the postal table cannot be enumerated: K-25, THREAT_MODEL T-20) and <c>POST /location/v1/search-points</c> (public:
/// the approximate point for a search near a postal code; in the body, so that the code is in no address or log). Errors are Problem Details with a stable <c>code</c>; the service defaults
/// derive the <c>type</c> URI from it and <c>Problems:TypeBaseUri</c>.
/// </summary>
internal static class LocationEndpoints
{
    public static IEndpointRouteBuilder MapLocationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/location/v1").WithTags("Location");
        group.MapGet("/countries/{code}", GetCountryAsync).WithName("GetCountry");
        group.MapGet("/postal-codes/{code}", LookupPostalCodeAsync).WithName("LookupPostalCode")
            .RequirePermission(Permissions.ListingManage)
            .RequireRateLimiting(Listings.DraftEndpoints.PostalLookupPolicy);
        group.MapPost("/search-points", FindSearchPointAsync).WithName("FindSearchPoint")
            .RequireRateLimiting(Listings.DraftEndpoints.SearchPointPolicy);
        return app;
    }

    private static async Task<Results<Ok<SearchPointResponse>, ProblemHttpResult>> FindSearchPointAsync(
        SearchPointRequest request, LocationService location, CancellationToken cancellationToken)
    {
        var result = await location.FindSearchPointAsync(request.Country, request.PostalCode, cancellationToken).ConfigureAwait(false);
        return result.Point is { } p
            ? TypedResults.Ok(new SearchPointResponse(p.CountryCode, p.PostalCode, p.Latitude, p.Longitude))
            : Refused(result.Outcome);
    }

    private static async Task<Results<Ok<CountryResponse>, ProblemHttpResult>> GetCountryAsync(
        string code, LocationService location, CancellationToken cancellationToken)
    {
        var country = await location.GetCountryAsync(code, cancellationToken).ConfigureAwait(false);
        return country is null
            ? Problem(StatusCodes.Status404NotFound, "location.country_not_found", "Country not found.")
            : TypedResults.Ok(CountryResponse.From(country));
    }

    private static async Task<Results<Ok<PostalAddressResponse>, ProblemHttpResult>> LookupPostalCodeAsync(
        string code, string? country, LocationService location, CancellationToken cancellationToken)
    {
        var result = await location.LookupPostalCodeAsync(country, code, cancellationToken).ConfigureAwait(false);
        return result.Address is { } address ? TypedResults.Ok(PostalAddressResponse.From(address)) : Refused(result.Outcome);
    }

    private static ProblemHttpResult Refused(PostalLookupOutcome outcome) => outcome switch
    {
        PostalLookupOutcome.InvalidFormat => Problem(StatusCodes.Status400BadRequest, "location.postal_code_invalid", "The postal code format is not valid for this country."),
        PostalLookupOutcome.CountryNotFound => Problem(StatusCodes.Status404NotFound, "location.country_not_found", "Country not found."),
        PostalLookupOutcome.Unavailable => Problem(StatusCodes.Status503ServiceUnavailable, "location.address_service_unavailable", "The address search is not available at the moment. Try again later."),
        _ => Problem(StatusCodes.Status404NotFound, "location.postal_code_not_found", "Postal code not found."),
    };

    private static ProblemHttpResult Problem(int status, string code, string title) =>
        TypedResults.Problem(
            statusCode: status,
            title: title,
            extensions: new Dictionary<string, object?> { ["code"] = code });
}

internal sealed record SearchPointRequest(string? Country, string? PostalCode);

/// <summary>A point rounded to about 100 metres; it carries nothing of the address.</summary>
internal sealed record SearchPointResponse(string CountryCode, string PostalCode, double Latitude, double Longitude);

internal sealed record NameResponse(string En, string? My)
{
    public static NameResponse From(NameDto name) => new(name.En, name.My);
}

internal sealed record CountryResponse(
    string Code,
    NameResponse Name,
    string Currency,
    string TimeZone,
    IReadOnlyList<string> DefaultLanguages,
    string PostalCodePattern,
    string? AddressFormat)
{
    public static CountryResponse From(CountryDto c) =>
        new(c.Code, NameResponse.From(c.Name), c.CurrencyCode, c.TimeZoneId, c.DefaultLanguages, c.PostalCodePattern, c.AddressFormat);
}

internal sealed record PointResponse(double Latitude, double Longitude);

internal sealed record StationLineResponse(string LineCode, string StationCode, string Colour);

/// <summary><c>distanceKind</c> is always <c>straight_line</c> in the MVP (FR-SRCH-03: label distances as such).</summary>
internal sealed record NearbyStationResponse(int StationId, NameResponse Name, IReadOnlyList<StationLineResponse> Lines, int DistanceM, string DistanceKind);

internal sealed record PostalAddressResponse(
    string CountryCode,
    string PostalCode,
    string? Block,
    string Street,
    string? Building,
    PointResponse Location,
    IReadOnlyList<NearbyStationResponse> NearbyStations)
{
    public static PostalAddressResponse From(PostalAddressDto a) => new(
        a.CountryCode, a.PostalCode, a.Block, a.Street, a.Building,
        new PointResponse(a.Location.Latitude, a.Location.Longitude),
        [.. a.NearbyStations.Select(s => new NearbyStationResponse(
            s.StationId, NameResponse.From(s.Name),
            [.. s.Lines.Select(l => new StationLineResponse(l.LineCode, l.StationCode, l.Colour))],
            s.DistanceMeters, "straight_line"))]);
}
