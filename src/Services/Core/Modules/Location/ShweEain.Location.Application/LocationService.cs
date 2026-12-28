using ShweEain.Location.Domain;

namespace ShweEain.Location.Application;

public enum PostalLookupOutcome
{
    Found,
    InvalidFormat,
    NotFound,
    CountryNotFound,

    /// <summary>The code is not stored and the address service did not answer; it may exist.</summary>
    Unavailable,
}

public sealed record PostalLookupResult(PostalLookupOutcome Outcome, PostalAddressDto? Address = null);

/// <summary>
/// Where a search by postal code measures from: the point rounded to about 100 metres and nothing of the address, so
/// that this public answer is no copy of the address data (K-25).
/// </summary>
public sealed record SearchPointDto(string CountryCode, string PostalCode, double Latitude, double Longitude);

public sealed record SearchPointResult(PostalLookupOutcome Outcome, SearchPointDto? Point = null);

/// <summary>Location use cases: country configuration and postal-code lookup with nearby stations (FR-LST-03).</summary>
public sealed class LocationService(ILocationQueries queries, LocationOptions options, TimeProvider clock, IAddressSource? addresses = null)
{
    /// <summary>Three decimals of a degree: steps of about 110 metres in Singapore.</summary>
    private const int SearchPointDecimals = 3;

    /// <summary>An active country, or <c>null</c> when it does not exist or is inactive.</summary>
    public async Task<CountryDto?> GetCountryAsync(string? countryCode, CancellationToken cancellationToken)
    {
        var country = await FindActiveCountryAsync(countryCode, cancellationToken).ConfigureAwait(false);
        return country is null ? null : CountryDto.From(country);
    }

    /// <summary>
    /// Looks up a postal code in a country (the configured default when none is given) and lists the open stations
    /// within the configured radius, nearest first. The format is checked against the country's pattern first, so a
    /// malformed code is reported as such and never reaches the database.
    /// </summary>
    public async Task<PostalLookupResult> LookupPostalCodeAsync(string? countryCode, string? postalCode, CancellationToken cancellationToken)
    {
        var (outcome, country, address) = await FindAddressAsync(countryCode, postalCode, AddressPurpose.Posting, cancellationToken).ConfigureAwait(false);
        if (country is null || address is null)
        {
            return new PostalLookupResult(outcome);
        }

        var stations = await queries.FindNearbyStationsAsync(
            country.Code, address.Location, options.NearbyStationRadiusMeters, country.Today(clock), options.NearbyStationLimit,
            cancellationToken).ConfigureAwait(false);

        return new PostalLookupResult(PostalLookupOutcome.Found, new PostalAddressDto(
            address.CountryCode, address.PostalCode, address.Block, address.Street, address.Building,
            GeoPointDto.From(address.Location), stations));
    }

    /// <summary>The approximate point of a postal code, for anyone who searches rooms near it.</summary>
    public async Task<SearchPointResult> FindSearchPointAsync(string? countryCode, string? postalCode, CancellationToken cancellationToken)
    {
        var (outcome, _, address) = await FindAddressAsync(countryCode, postalCode, AddressPurpose.Searching, cancellationToken).ConfigureAwait(false);
        return address is null
            ? new SearchPointResult(outcome)
            : new SearchPointResult(outcome, new SearchPointDto(
                address.CountryCode, address.PostalCode, Math.Round(address.Location.Latitude, SearchPointDecimals), Math.Round(address.Location.Longitude, SearchPointDecimals)));
    }

    /// <summary>The name of the area a stored postal code lies in; null when either is not known. Never asks the address source.</summary>
    public async Task<NameDto?> FindTownAsync(string countryCode, string postalCode, CancellationToken cancellationToken)
    {
        if (await queries.FindPostalAddressAsync(countryCode, postalCode, cancellationToken).ConfigureAwait(false) is not { AreaId: { } areaId })
        {
            return null;
        }

        var areas = await queries.FindAreasAsync(countryCode, cancellationToken).ConfigureAwait(false);
        return areas.FirstOrDefault(a => a.AreaId == areaId)?.Name;
    }

    private async Task<(PostalLookupOutcome Outcome, Country? Country, PostalAddress? Address)> FindAddressAsync(
        string? countryCode, string? postalCode, AddressPurpose purpose, CancellationToken cancellationToken)
    {
        var country = await FindActiveCountryAsync(string.IsNullOrWhiteSpace(countryCode) ? options.DefaultCountryCode : countryCode, cancellationToken).ConfigureAwait(false);
        if (country is null)
        {
            return (PostalLookupOutcome.CountryNotFound, null, null);
        }

        var code = country.NormalizePostalCode(postalCode);
        if (code is null)
        {
            return (PostalLookupOutcome.InvalidFormat, country, null);
        }

        var address = await queries.FindPostalAddressAsync(country.Code, code, cancellationToken).ConfigureAwait(false);
        if (address is null && addresses is not null)
        {
            var asked = await addresses.FindAsync(country, code, purpose, cancellationToken).ConfigureAwait(false);
            if (asked.Status == AddressSourceStatus.Unavailable)
            {
                return (PostalLookupOutcome.Unavailable, country, null);
            }

            address = asked.Address;
        }

        return (address is null ? PostalLookupOutcome.NotFound : PostalLookupOutcome.Found, country, address);
    }

    /// <summary>The open stations among <paramref name="stationIds"/> (unknown, future and closed ones are left out).</summary>
    public async Task<IReadOnlyList<StationDto>> GetOpenStationsAsync(string? countryCode, IReadOnlyCollection<int> stationIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stationIds);
        var country = await FindActiveCountryAsync(string.IsNullOrWhiteSpace(countryCode) ? options.DefaultCountryCode : countryCode, cancellationToken).ConfigureAwait(false);
        if (country is null || stationIds.Count == 0)
        {
            return [];
        }

        return await queries.FindOpenStationsAsync(country.Code, stationIds, country.Today(clock), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The country's transit line codes (empty for an unknown or inactive country).</summary>
    public async Task<IReadOnlyList<string>> GetLineCodesAsync(string? countryCode, CancellationToken cancellationToken)
    {
        var country = await FindActiveCountryAsync(string.IsNullOrWhiteSpace(countryCode) ? options.DefaultCountryCode : countryCode, cancellationToken).ConfigureAwait(false);
        return country is null ? [] : await queries.FindLineCodesAsync(country.Code, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The country's areas (empty for an unknown or inactive country).</summary>
    public async Task<IReadOnlyList<AreaDto>> GetAreasAsync(string? countryCode, CancellationToken cancellationToken)
    {
        var country = await FindActiveCountryAsync(string.IsNullOrWhiteSpace(countryCode) ? options.DefaultCountryCode : countryCode, cancellationToken).ConfigureAwait(false);
        return country is null ? [] : await queries.FindAreasAsync(country.Code, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Open stations within <paramref name="radiusMeters"/> (straight line) of a point, nearest first.</summary>
    public async Task<IReadOnlyList<NearbyStationDto>> FindStationsNearAsync(
        string? countryCode, double latitude, double longitude, int radiusMeters, int limit, CancellationToken cancellationToken)
    {
        var country = await FindActiveCountryAsync(string.IsNullOrWhiteSpace(countryCode) ? options.DefaultCountryCode : countryCode, cancellationToken).ConfigureAwait(false);
        return country is null
            ? []
            : await queries.FindNearbyStationsAsync(country.Code, GeoPoint.Create(latitude, longitude), radiusMeters, country.Today(clock), limit, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Country?> FindActiveCountryAsync(string? countryCode, CancellationToken cancellationToken)
    {
        string code;
        try
        {
            code = LocationCodes.CountryCode(countryCode);
        }
        catch (LocationDomainException)
        {
            return null;
        }

        var country = await queries.FindCountryAsync(code, cancellationToken).ConfigureAwait(false);
        return country is { IsActive: true } ? country : null;
    }
}
