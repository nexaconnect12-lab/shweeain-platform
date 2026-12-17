using System.Text.Json;
using ShweEain.Search.Application;

namespace ShweEain.Search.Tests;

public sealed class FilterTests
{
    private static readonly SearchOptions Options = new() { DefaultCountryCode = "SG" };

    private static SearchFilter Parse(string json) => JsonSerializer.Deserialize<SearchFilter>(json, SearchJson.Options)!;

    private static IReadOnlyDictionary<string, string[]> Errors(string json) => SearchFilterValidator.Validate(Parse(json), Options);

    [Fact]
    public void An_empty_filter_is_valid_and_normalises_to_defaults()
    {
        var normalized = SearchFilterValidator.Normalize(Parse("{}"), Options);
        Assert.Empty(Errors("{}"));
        Assert.Equal("SG", normalized.Country);
        Assert.Equal(SearchValues.BestMatch, normalized.Sort);
        Assert.Equal(1, normalized.FilterVersion);
    }

    [Theory]
    [InlineData("""{ "roomType": ["master"] }""")]
    [InlineData("""{ "price": { "basis": "per_room", "minimum": 1 } }""")]
    [InlineData("""{ "groupSize": "two" }""")]
    [InlineData("""{ "availability": { "moveIn": "15/01/2027" } }""")]
    public void Unknown_fields_and_wrong_types_are_rejected_not_ignored(string json) =>
        Assert.Throws<JsonException>(() => Parse(json));

    [Fact]
    public void Prices_are_accepted_as_numbers_or_strings()
    {
        var filter = Parse("""{ "price": { "basis": "per_room", "min": 700, "max": "1200.50" } }""");
        Assert.Equal(700m, filter.Price!.Min);
        Assert.Equal(1200.50m, filter.Price.Max);
    }

    [Theory]
    [InlineData("""{ "price": { "min": 700 } }""", "price.basis")]
    [InlineData("""{ "price": { "basis": "per_month" } }""", "price.basis")]
    [InlineData("""{ "price": { "basis": "per_room", "min": 900, "max": 800 } }""", "price")]
    [InlineData("""{ "sort": "price_asc" }""", "sort")]
    [InlineData("""{ "sort": "nearest_mrt" }""", "sort")]
    [InlineData("""{ "sort": "cheapest" }""", "sort")]
    [InlineData("""{ "roomTypes": ["master", "penthouse"] }""", "roomTypes")]
    [InlineData("""{ "cooking": ["unknown"] }""", "cooking")]
    [InlineData("""{ "bathroomTypes": ["unknown"] }""", "bathroomTypes")]
    [InlineData("""{ "ownerStaying": "unknown" }""", "ownerStaying")]
    [InlineData("""{ "groupSize": 0 }""", "groupSize")]
    [InlineData("""{ "maxSharing": 9 }""", "maxSharing")]
    [InlineData("""{ "availability": { "flexibleDays": 7 } }""", "availability.flexibleDays")]
    [InlineData("""{ "availability": { "leaseMonths": 0 } }""", "availability.leaseMonths")]
    [InlineData("""{ "recentlyConfirmedDays": 0 }""", "recentlyConfirmedDays")]
    [InlineData("""{ "requiredAmenities": [0] }""", "requiredAmenities")]
    [InlineData("""{ "maxDeposit": -1 }""", "maxDeposit")]
    [InlineData("""{ "filterVersion": 2 }""", "filterVersion")]
    [InlineData("""{ "country": "sg" }""", "country")]
    [InlineData("""{ "excludeViewed": true }""", "excludeViewed")]
    [InlineData("""{ "location": { "stations": [101] } }""", "location")]
    public void Invalid_or_unavailable_inputs_are_reported_per_field(string json, string field) =>
        Assert.Contains(field, Errors(json).Keys);

    [Fact]
    public void Limits_come_from_configuration()
    {
        var options = new SearchOptions { DefaultCountryCode = "SG", MaxRequiredAmenities = 2, MaxKeywordLength = 10 };
        var errors = SearchFilterValidator.Validate(Parse("""{ "requiredAmenities": [1, 2, 3], "keywords": "near the big park" }"""), options);
        Assert.Contains("requiredAmenities", errors.Keys);
        Assert.Contains("keywords", errors.Keys);
    }

    [Fact]
    public void Price_sort_with_basis_and_false_flags_are_valid()
    {
        Assert.Empty(Errors("""{ "price": { "basis": "per_bed" }, "sort": "price_desc", "noDeposit": false, "hasPhotos": false }"""));
    }

    [Fact]
    public void Normalisation_makes_equivalent_filters_hash_alike()
    {
        var a = SearchFilterValidator.Normalize(Parse("""{ "roomTypes": ["common", "master", "master"], "keywords": "  NTU ", "noDeposit": false }"""), Options);
        var b = SearchFilterValidator.Normalize(Parse("""{ "roomTypes": ["master", "common"], "keywords": "NTU", "cooking": [] }"""), Options);
        var c = SearchFilterValidator.Normalize(Parse("""{ "roomTypes": ["master"] }"""), Options);

        Assert.Equal(["common", "master"], a.RoomTypes);
        Assert.Equal("NTU", a.Keywords);
        Assert.Null(a.NoDeposit);
        Assert.Null(b.Cooking);
        Assert.Equal(SearchFilterValidator.Hash(a), SearchFilterValidator.Hash(b));
        Assert.NotEqual(SearchFilterValidator.Hash(a), SearchFilterValidator.Hash(c));
    }

    [Fact]
    public void Amounts_hash_the_same_whatever_their_written_scale()
    {
        var a = SearchFilterValidator.Normalize(Parse("""{ "price": { "basis": "per_room", "max": 700 }, "maxDeposit": 1000, "maxMoveInTotal": 2000 }"""), Options);
        var b = SearchFilterValidator.Normalize(Parse("""{ "price": { "basis": "per_room", "max": "700.00" }, "maxDeposit": 1000.0, "maxMoveInTotal": "2000.000" }"""), Options);
        Assert.Equal(SearchFilterValidator.Hash(a), SearchFilterValidator.Hash(b));
        Assert.Equal(700m, b.Price!.Max);
    }

    [Fact]
    public void Errors_never_echo_the_rejected_input_and_keywords_reject_control_characters()
    {
        var errors = Errors("""{ "roomTypes": ["<script>alert(1)</script>"], "keywords": "NTU\u0000room" }""");
        Assert.DoesNotContain(errors.SelectMany(e => e.Value), m => m.Contains("script", StringComparison.Ordinal));
        Assert.Contains("keywords", errors.Keys);
    }

    [Fact]
    public void Blank_keywords_are_not_applied()
    {
        Assert.Null(SearchFilterValidator.Normalize(Parse("""{ "keywords": "   " }"""), Options).Keywords);
    }
}
