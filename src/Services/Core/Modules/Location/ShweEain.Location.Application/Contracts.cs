using System.ComponentModel.DataAnnotations;
using ShweEain.Location.Domain;

namespace ShweEain.Location.Application;

/// <summary>Settings of the Location module (configuration section <c>Location</c>). No defaults for business values.</summary>
public sealed class LocationOptions
{
    public const string SectionName = "Location";

    /// <summary>Country used when a request does not name one, for example <c>SG</c>.</summary>
    [Required, RegularExpression("^[A-Z]{2}$")]
    public string DefaultCountryCode { get; set; } = string.Empty;

    /// <summary>Radius for "nearby stations" on a postal-code lookup (straight-line metres).</summary>
    [Range(100, 5000)]
    public int NearbyStationRadiusMeters { get; set; }

    /// <summary>Maximum number of nearby stations returned.</summary>
    [Range(1, 20)]
    public int NearbyStationLimit { get; set; }

    /// <summary>A station entered in the admin portal must be this close to some other station (catches mistyped coordinates).</summary>
    [Range(1000, 1_000_000)]
    public int MaxStationGapMeters { get; set; } = 10_000;
}

public sealed record NameDto(string En, string? My)
{
    public static NameDto From(LocalizedName name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return new NameDto(name.En, name.My);
    }
}

public sealed record GeoPointDto(double Latitude, double Longitude)
{
    public static GeoPointDto From(GeoPoint point) => new(point.Latitude, point.Longitude);
}

public sealed record CountryDto(
    string Code,
    NameDto Name,
    string CurrencyCode,
    string TimeZoneId,
    IReadOnlyList<string> DefaultLanguages,
    string PostalCodePattern,
    string? AddressFormat)
{
    public static CountryDto From(Country country)
    {
        ArgumentNullException.ThrowIfNull(country);
        return new CountryDto(country.Code, NameDto.From(country.Name), country.CurrencyCode, country.TimeZoneId,
            [.. country.DefaultLanguages], country.PostalCodePattern, country.AddressFormat);
    }
}

/// <summary>A line a station is on, with the station's code and the line colour.</summary>
public sealed record StationLineDto(string LineCode, string StationCode, string Colour);

/// <summary>An open station near a point. Distance is straight-line (MRT_SEARCH_DESIGN.md §2).</summary>
public sealed record NearbyStationDto(int StationId, NameDto Name, IReadOnlyList<StationLineDto> Lines, int DistanceMeters);

/// <summary>A station with its lines (Phase 15: stations named in Room Wanted requests).</summary>
public sealed record StationDto(int StationId, NameDto Name, IReadOnlyList<StationLineDto> Lines);

/// <summary>An area people know a place by; <paramref name="ParentId"/> is the broader area it is in (regions have none).</summary>
public sealed record AreaDto(int AreaId, AreaType Type, NameDto Name, int? ParentId);

public sealed record PostalAddressDto(
    string CountryCode,
    string PostalCode,
    string? Block,
    string Street,
    string? Building,
    GeoPointDto Location,
    IReadOnlyList<NearbyStationDto> NearbyStations);

/// <summary>Read access to location data. Implemented by the infrastructure layer.</summary>
public interface ILocationQueries
{
    Task<Country?> FindCountryAsync(string countryCode, CancellationToken cancellationToken);

    Task<PostalAddress?> FindPostalAddressAsync(string countryCode, string postalCode, CancellationToken cancellationToken);

    /// <summary>
    /// Stations of <paramref name="countryCode"/> open on <paramref name="onDate"/> within <paramref name="radiusMeters"/>
    /// of <paramref name="point"/>, nearest first, at most <paramref name="limit"/>.
    /// </summary>
    Task<IReadOnlyList<NearbyStationDto>> FindNearbyStationsAsync(
        string countryCode, GeoPoint point, int radiusMeters, DateOnly onDate, int limit, CancellationToken cancellationToken);

    /// <summary>The stations among <paramref name="stationIds"/> of <paramref name="countryCode"/> open on <paramref name="onDate"/>, with their lines.</summary>
    Task<IReadOnlyList<StationDto>> FindOpenStationsAsync(string countryCode, IReadOnlyCollection<int> stationIds, DateOnly onDate, CancellationToken cancellationToken);

    /// <summary>The codes of every transit line of <paramref name="countryCode"/>.</summary>
    Task<IReadOnlyList<string>> FindLineCodesAsync(string countryCode, CancellationToken cancellationToken);

    /// <summary>Every area of <paramref name="countryCode"/>, whatever its type.</summary>
    Task<IReadOnlyList<AreaDto>> FindAreasAsync(string countryCode, CancellationToken cancellationToken);
}
