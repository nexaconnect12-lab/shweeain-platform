using ShweEain.Location.Application;
using ShweEain.Location.Domain;

namespace ShweEain.Location.Tests;

public sealed class LocationServiceTests
{
    private static readonly LocationOptions Options = new() { DefaultCountryCode = "SG", NearbyStationRadiusMeters = 1500, NearbyStationLimit = 3 };

    // 2026-12-16 17:30 UTC = 2026-12-17 in Singapore.
    private static readonly FixedClock Clock = new(new DateTimeOffset(2026, 12, 16, 17, 30, 0, TimeSpan.Zero));

    [Fact]
    public async Task Found_address_includes_nearby_stations_with_configured_radius_limit_and_country_date()
    {
        var queries = new FakeQueries();
        var service = new LocationService(queries, Options, Clock);

        var result = await service.LookupPostalCodeAsync(null, " 990 001 ", CancellationToken.None);

        Assert.Equal(PostalLookupOutcome.Found, result.Outcome);
        Assert.Equal("990001", result.Address!.PostalCode);
        Assert.Single(result.Address.NearbyStations);
        Assert.Equal(("SG", 1500, new DateOnly(2026, 12, 17), 3), queries.LastNearbyCall);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task Empty_country_means_the_configured_default(string country)
    {
        var result = await new LocationService(new FakeQueries(), Options, Clock).LookupPostalCodeAsync(country, "990001", CancellationToken.None);
        Assert.Equal(PostalLookupOutcome.Found, result.Outcome);
    }

    [Fact]
    public async Task Invalid_format_never_queries_the_address()
    {
        var queries = new FakeQueries();
        var result = await new LocationService(queries, Options, Clock).LookupPostalCodeAsync("SG", "12-34", CancellationToken.None);

        Assert.Equal(PostalLookupOutcome.InvalidFormat, result.Outcome);
        Assert.False(queries.AddressQueried);
    }

    [Fact]
    public async Task Unknown_postal_code_is_not_found()
    {
        var result = await new LocationService(new FakeQueries(), Options, Clock).LookupPostalCodeAsync("SG", "990999", CancellationToken.None);
        Assert.Equal(PostalLookupOutcome.NotFound, result.Outcome);
    }

    [Theory]
    [InlineData("MY")]   // not in data
    [InlineData("XX1")]  // malformed
    [InlineData("ZZ")]   // inactive
    public async Task Unknown_malformed_or_inactive_country_is_not_found(string country)
    {
        var service = new LocationService(new FakeQueries(), Options, Clock);

        Assert.Equal(PostalLookupOutcome.CountryNotFound, (await service.LookupPostalCodeAsync(country, "990001", CancellationToken.None)).Outcome);
        Assert.Null(await service.GetCountryAsync(country, CancellationToken.None));
    }

    [Fact]
    public async Task A_search_point_is_rounded_and_asks_as_a_searcher()
    {
        var addresses = new FakeAddresses();
        var service = new LocationService(new FakeQueries(), Options, Clock, addresses);

        Assert.Equal(new SearchPointDto("SG", "990001", 1.3, 103.76), (await service.FindSearchPointAsync(null, "990 001", CancellationToken.None)).Point);
        Assert.Equal(new SearchPointDto("SG", "990002", 1.301, 103.812), (await service.FindSearchPointAsync("SG", "990002", CancellationToken.None)).Point);
        await service.LookupPostalCodeAsync("SG", "990002", CancellationToken.None);

        Assert.Equal([AddressPurpose.Searching, AddressPurpose.Posting], addresses.Asked);
        Assert.Equal(PostalLookupOutcome.InvalidFormat, (await service.FindSearchPointAsync("SG", null, CancellationToken.None)).Outcome);
        Assert.Equal(PostalLookupOutcome.CountryNotFound, (await service.FindSearchPointAsync("MY", "990001", CancellationToken.None)).Outcome);
    }

    [Fact]
    public async Task Country_is_returned_with_its_configuration()
    {
        var country = await new LocationService(new FakeQueries(), Options, Clock).GetCountryAsync("sg", CancellationToken.None);

        Assert.NotNull(country);
        Assert.Equal("SGD", country.CurrencyCode);
        Assert.Equal(["en", "my"], country.DefaultLanguages);
    }

    private sealed class FakeAddresses : IAddressSource
    {
        public List<AddressPurpose> Asked { get; } = [];

        public Task<AddressSourceResult> FindAsync(Country country, string postalCode, AddressPurpose purpose, CancellationToken cancellationToken)
        {
            Asked.Add(purpose);
            return Task.FromResult(new AddressSourceResult(
                AddressSourceStatus.Found, PostalAddress.Create(country, postalCode, "2", "Synthetic Road", null, GeoPoint.Create(1.30123, 103.81249))));
        }
    }

    private sealed class FakeQueries : ILocationQueries
    {
        private readonly Dictionary<string, Country> _countries = new()
        {
            ["SG"] = Make.Singapore(),
            ["ZZ"] = Country.Create("ZZ", Make.Name("Inactive"), "XXX", "UTC", ["en"], "[0-9]{6}", null, isActive: false),
        };

        public bool AddressQueried { get; private set; }

        public (string Country, int Radius, DateOnly Date, int Limit)? LastNearbyCall { get; private set; }

        public Task<Country?> FindCountryAsync(string countryCode, CancellationToken cancellationToken) =>
            Task.FromResult(_countries.GetValueOrDefault(countryCode));

        public Task<PostalAddress?> FindPostalAddressAsync(string countryCode, string postalCode, CancellationToken cancellationToken)
        {
            AddressQueried = true;
            return Task.FromResult(postalCode == "990001"
                ? PostalAddress.Create(_countries["SG"], "990001", "1", "Synthetic Road", null, GeoPoint.Create(1.3, 103.76))
                : null);
        }

        public Task<IReadOnlyList<StationDto>> FindOpenStationsAsync(string countryCode, IReadOnlyCollection<int> stationIds, DateOnly onDate, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<StationDto>>([]);

        public Task<IReadOnlyList<string>> FindLineCodesAsync(string countryCode, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<string>>([]);

        public Task<IReadOnlyList<AreaDto>> FindAreasAsync(string countryCode, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AreaDto>>([]);

        public Task<IReadOnlyList<NearbyStationDto>> FindNearbyStationsAsync(
            string countryCode, GeoPoint point, int radiusMeters, DateOnly onDate, int limit, CancellationToken cancellationToken)
        {
            LastNearbyCall = (countryCode, radiusMeters, onDate, limit);
            IReadOnlyList<NearbyStationDto> stations = [new NearbyStationDto(1, new NameDto("Central", null), [new StationLineDto("RDL", "RD4", "#D42E12")], 120)];
            return Task.FromResult(stations);
        }
    }
}
