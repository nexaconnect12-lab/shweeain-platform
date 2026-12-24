using System.Text;
using ShweEain.Location.Domain;

namespace ShweEain.Location.Tests;

internal static class Make
{
    public static LocalizedName Name(string en = "Name", string? my = null) => LocalizedName.Create(en, my);

    public static Country Singapore(string pattern = "[0-9]{6}", bool active = true) =>
        Country.Create("SG", Name("Singapore", "စင်ကာပူ"), "SGD", "Asia/Singapore", ["en", "my"], pattern, null, active);

    public static TransitLine Line(string code = "RDL", string country = "SG") =>
        TransitLine.Create(country, code, TransportType.Mrt, "#D42E12", Name(code), 1);

    public static GeoPoint Point => GeoPoint.Create(1.3, 103.8);
}

public sealed class LocalizedNameTests
{
    [Fact]
    public void Trims_and_normalises_to_NFC()
    {
        // "ေ" + combining sequences are already NFC in Myanmar; use a Latin decomposed é to prove normalisation.
        var decomposed = "Café";
        var name = LocalizedName.Create($"  {decomposed}  ", null);

        Assert.Equal("Café", name.En);
        Assert.True(name.En.IsNormalized(NormalizationForm.FormC));
    }

    [Fact]
    public void English_is_required_and_Myanmar_is_optional()
    {
        Assert.Equal("location.name_required", Assert.Throws<LocationDomainException>(() => LocalizedName.Create("  ", "ဗဟို")).Code);
        Assert.Null(LocalizedName.Create("Central", " ").My);
    }

    [Fact]
    public void Myanmar_name_must_contain_Myanmar_characters()
    {
        Assert.Equal("location.name_my_invalid", Assert.Throws<LocationDomainException>(() => LocalizedName.Create("Central", "Central")).Code);
        Assert.Equal("ဗဟို", LocalizedName.Create("Central", "ဗဟို").My);
    }

    [Fact]
    public void Falls_back_to_English_when_Myanmar_is_missing()
    {
        Assert.Equal("ဗဟို", LocalizedName.Create("Central", "ဗဟို").For("my"));
        Assert.Equal("Central", LocalizedName.Create("Central", null).For("my"));
        Assert.Equal("Central", LocalizedName.Create("Central", "ဗဟို").For("en"));
    }

    [Fact]
    public void Rejects_names_over_the_limit()
    {
        Assert.Equal("location.name_too_long", Assert.Throws<LocationDomainException>(() => LocalizedName.Create(new string('a', LocalizedName.MaxLength + 1), null)).Code);
    }
}

public sealed class CodeTests
{
    [Theory]
    [InlineData("sg", "SG")]
    [InlineData(" SG ", "SG")]
    public void Country_codes_are_normalised(string input, string expected) => Assert.Equal(expected, LocationCodes.CountryCode(input));

    [Theory]
    [InlineData("S")]
    [InlineData("SGP")]
    [InlineData("S1")]
    [InlineData(null)]
    public void Invalid_country_codes_are_rejected(string? input) =>
        Assert.Equal("location.country_code_invalid", Assert.Throws<LocationDomainException>(() => LocationCodes.CountryCode(input)).Code);

    [Theory]
    [InlineData("NS24")]
    [InlineData("CE1")]
    [InlineData("STC")]
    [InlineData("BP6")]
    [InlineData("ns1")]
    public void Valid_station_codes(string code) => Assert.Equal(code.ToUpperInvariant(), LocationCodes.StationCode(code));

    [Theory]
    [InlineData("N")]
    [InlineData("NS123")]
    [InlineData("24NS")]
    [InlineData("ABCD1")]
    [InlineData("NS-1")]
    public void Invalid_station_codes(string code) =>
        Assert.Equal("location.station_code_invalid", Assert.Throws<LocationDomainException>(() => LocationCodes.StationCode(code)).Code);

    [Theory]
    [InlineData("SYN-STN-001")]
    [InlineData("SG-CENTRAL")]
    public void Valid_keys(string key) => Assert.Equal(key, LocationCodes.ExternalKey(key));

    [Theory]
    [InlineData("-LEADING")]
    [InlineData("TRAILING-")]
    [InlineData("HAS SPACE")]
    [InlineData("X")]
    public void Invalid_keys(string key) =>
        Assert.Equal("location.key_invalid", Assert.Throws<LocationDomainException>(() => LocationCodes.ExternalKey(key)).Code);

    [Theory]
    [InlineData(91, 0)]
    [InlineData(-91, 0)]
    [InlineData(0, 181)]
    [InlineData(double.NaN, 0)]
    public void Points_must_be_within_WGS84_ranges(double lat, double lon) =>
        Assert.Equal("location.point_invalid", Assert.Throws<LocationDomainException>(() => GeoPoint.Create(lat, lon)).Code);
}

public sealed class CountryTests
{
    [Theory]
    [InlineData("990001", "990001")]
    [InlineData(" 990 001 ", "990001")]
    public void Postal_codes_are_normalised_and_checked_against_the_country_pattern(string input, string expected) =>
        Assert.Equal(expected, Make.Singapore().NormalizePostalCode(input));

    [Theory]
    [InlineData("99000")]
    [InlineData("9900011")]
    [InlineData("ABCDEF")]
    [InlineData("")]
    [InlineData(null)]
    public void Invalid_postal_codes_return_null(string? input) => Assert.Null(Make.Singapore().NormalizePostalCode(input));

    [Fact]
    public void Postal_pattern_matches_the_whole_input_even_if_not_anchored()
    {
        // The stored pattern "[0-9]{6}" would match inside "1234567" without anchors; the country anchors it.
        Assert.Null(Make.Singapore("[0-9]{6}").NormalizePostalCode("1234567"));
    }

    [Fact]
    public void Postal_format_comes_from_country_data()
    {
        var fourDigits = Make.Singapore("[0-9]{4}");
        Assert.Equal("1234", fourDigits.NormalizePostalCode("1234"));
        Assert.Null(fourDigits.NormalizePostalCode("990001"));
    }

    [Theory]
    [InlineData("SG", "SGD", "Not/AZone", "[0-9]{6}", "location.time_zone_invalid")]
    [InlineData("SG", "SG", "Asia/Singapore", "[0-9]{6}", "location.currency_code_invalid")]
    [InlineData("SG", "SGD", "Asia/Singapore", "([0-9]", "location.postal_pattern_invalid")]
    public void Invalid_configuration_is_rejected(string code, string currency, string zone, string pattern, string expected) =>
        Assert.Equal(expected, Assert.Throws<LocationDomainException>(() =>
            Country.Create(code, Make.Name(), currency, zone, ["en"], pattern, null, true)).Code);

    [Theory]
    [InlineData("(?x)[0-9]{6}#")]   // valid alone; the comment would swallow the closing group once anchored
    [InlineData("([0-9])\\1{5}")]   // backreference: not supported by the linear-time engine
    [InlineData("(?=[0-9])[0-9]{6}")] // lookahead: likewise
    public void Patterns_that_cannot_run_safely_are_rejected_when_stored(string pattern) =>
        Assert.Equal("location.postal_pattern_invalid", Assert.Throws<LocationDomainException>(() => Make.Singapore(pattern)).Code);

    [Fact]
    public void Overlong_input_is_rejected_before_matching()
    {
        var country = Make.Singapore("[0-9 ]+");
        Assert.Equal("990001", country.NormalizePostalCode("990001"));
        Assert.Null(country.NormalizePostalCode(new string(' ', Country.MaxPostalInputLength) + "990001"));
    }

    [Fact]
    public void A_changed_pattern_takes_effect_immediately()
    {
        var country = Make.Singapore();
        Assert.Equal("990001", country.NormalizePostalCode("990001"));

        country.Update(Make.Name("Singapore", "စင်ကာပူ"), "SGD", "Asia/Singapore", ["en", "my"], "[0-9]{4}", null, true);

        Assert.Null(country.NormalizePostalCode("990001"));
        Assert.Equal("1234", country.NormalizePostalCode("1234"));
    }

    [Fact]
    public void At_least_one_language_is_required() =>
        Assert.Equal("location.language_required", Assert.Throws<LocationDomainException>(() =>
            Country.Create("SG", Make.Name(), "SGD", "Asia/Singapore", [], "[0-9]{6}", null, true)).Code);

    [Fact]
    public void Today_uses_the_country_time_zone()
    {
        // 2026-12-16 17:30 UTC is already 2026-12-17 01:30 in Singapore (UTC+8).
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 16, 17, 30, 0, TimeSpan.Zero));
        Assert.Equal(new DateOnly(2026, 12, 17), Make.Singapore().Today(clock));
    }

    [Fact]
    public void Update_reports_whether_anything_changed()
    {
        var country = Make.Singapore();
        Assert.False(country.Update(Make.Name("Singapore", "စင်ကာပူ"), "SGD", "Asia/Singapore", ["en", "my"], "[0-9]{6}", null, true));
        Assert.True(country.Update(Make.Name("Singapore", "စင်ကာပူ"), "SGD", "Asia/Singapore", ["my", "en"], "[0-9]{6}", null, true));
    }
}

public sealed class AreaTests
{
    [Fact]
    public void Hierarchy_must_go_from_broad_to_narrow()
    {
        var region = Area.Create("SYN-CENTRAL", "SG", AreaType.Region, Make.Name(), null);
        var planning = Area.Create("SYN-TOWN", "SG", AreaType.PlanningArea, Make.Name(), region);

        Assert.Same(region, planning.Parent);
        Assert.Equal("location.area_parent_invalid", Assert.Throws<LocationDomainException>(() =>
            Area.Create("SYN-BAD", "SG", AreaType.Region, Make.Name(), planning)).Code);
        Assert.Equal("location.area_parent_invalid", Assert.Throws<LocationDomainException>(() =>
            Area.Create("SYN-SAME", "SG", AreaType.PlanningArea, Make.Name(), planning)).Code);
    }

    [Fact]
    public void Only_regions_can_be_top_level() =>
        Assert.Equal("location.area_parent_required", Assert.Throws<LocationDomainException>(() =>
            Area.Create("SYN-TOWN", "SG", AreaType.PlanningArea, Make.Name(), null)).Code);

    [Fact]
    public void Parent_must_be_in_the_same_country()
    {
        var other = Area.Create("MY-CENTRAL", "MY", AreaType.Region, Make.Name(), null);
        Assert.Equal("location.area_parent_invalid", Assert.Throws<LocationDomainException>(() =>
            Area.Create("SYN-TOWN", "SG", AreaType.PlanningArea, Make.Name(), other)).Code);
    }
}

public sealed class TransitTests
{
    [Theory]
    [InlineData("#d42e12", "#D42E12")]
    [InlineData(" #009645 ", "#009645")]
    public void Line_colours_are_normalised(string input, string expected) =>
        Assert.Equal(expected, TransitLine.Create("SG", "RDL", TransportType.Mrt, input, Make.Name(), 1).Colour);

    [Theory]
    [InlineData("red")]
    [InlineData("#12345")]
    [InlineData("#GGGGGG")]
    public void Invalid_colours_are_rejected(string colour) =>
        Assert.Equal("location.line_colour_invalid", Assert.Throws<LocationDomainException>(() =>
            TransitLine.Create("SG", "RDL", TransportType.Mrt, colour, Make.Name(), 1)).Code);

    [Fact]
    public void Interchange_is_one_station_on_several_lines()
    {
        var red = Make.Line("RDL");
        var green = Make.Line("GRL");
        var station = TransitStation.Create("SYN-STN-CENTRAL", "SG", Make.Name("Central"), Make.Point, new DateOnly(1990, 3, 1), null,
            [new StationLineSpec(red, "rd4", 4), new StationLineSpec(green, "GR4", 4)]);

        Assert.True(station.IsInterchange);
        Assert.Equal(["GR4", "RD4"], station.Lines.Select(l => l.StationCode).Order());
    }

    [Fact]
    public void A_station_needs_a_line_and_each_line_at_most_once()
    {
        var red = Make.Line("RDL");
        Assert.Equal("location.station_lines_required", Assert.Throws<LocationDomainException>(() =>
            TransitStation.Create("SYN-STN-A", "SG", Make.Name(), Make.Point, new DateOnly(2000, 1, 1), null, [])).Code);
        Assert.Equal("location.station_line_duplicate", Assert.Throws<LocationDomainException>(() =>
            TransitStation.Create("SYN-STN-A", "SG", Make.Name(), Make.Point, new DateOnly(2000, 1, 1), null,
                [new StationLineSpec(red, "RD1", 1), new StationLineSpec(red, "RD2", 2)])).Code);
    }

    [Fact]
    public void Lines_must_be_in_the_station_country_and_sequences_start_at_1()
    {
        Assert.Equal("location.station_line_country", Assert.Throws<LocationDomainException>(() =>
            TransitStation.Create("SYN-STN-A", "SG", Make.Name(), Make.Point, new DateOnly(2000, 1, 1), null,
                [new StationLineSpec(Make.Line("RDL", "MY"), "RD1", 1)])).Code);
        Assert.Equal("location.station_sequence_invalid", Assert.Throws<LocationDomainException>(() =>
            TransitStation.Create("SYN-STN-A", "SG", Make.Name(), Make.Point, new DateOnly(2000, 1, 1), null,
                [new StationLineSpec(Make.Line(), "RD1", 0)])).Code);
    }

    [Fact]
    public void A_station_must_close_after_it_opens() =>
        Assert.Equal("location.station_dates_invalid", Assert.Throws<LocationDomainException>(() =>
            TransitStation.Create("SYN-STN-A", "SG", Make.Name(), Make.Point, new DateOnly(2000, 1, 1), new DateOnly(2000, 1, 1),
                [new StationLineSpec(Make.Line(), "RD1", 1)])).Code);

    [Theory]
    [InlineData("2029-12-31", false)] // before opening: future station
    [InlineData("2030-06-01", true)]  // opening day
    [InlineData("2034-12-31", true)]  // last day in service
    [InlineData("2035-01-01", false)] // closing day: no longer in service
    public void Open_dates_are_inclusive_of_opening_and_exclusive_of_closing(string date, bool open)
    {
        var station = TransitStation.Create("SYN-STN-A", "SG", Make.Name(), Make.Point, new DateOnly(2030, 6, 1), new DateOnly(2035, 1, 1),
            [new StationLineSpec(Make.Line(), "RD1", 1)]);
        Assert.Equal(open, station.IsOpenOn(DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void Updating_lines_keeps_unchanged_memberships_and_reports_changes()
    {
        var red = Make.Line("RDL");
        var green = Make.Line("GRL");
        var station = TransitStation.Create("SYN-STN-A", "SG", Make.Name(), Make.Point, new DateOnly(2000, 1, 1), null,
            [new StationLineSpec(red, "RD1", 1)]);
        var redMembership = station.Lines.Single();

        Assert.False(station.Update(Make.Name(), Make.Point, new DateOnly(2000, 1, 1), null, [new StationLineSpec(red, "RD1", 1)]));
        Assert.True(station.Update(Make.Name(), Make.Point, new DateOnly(2000, 1, 1), null,
            [new StationLineSpec(red, "RD1", 1), new StationLineSpec(green, "GR1", 1)]));

        Assert.Same(redMembership, station.Lines.Single(l => l.Line.Code == "RDL"));
        Assert.True(station.IsInterchange);

        Assert.True(station.Update(Make.Name(), Make.Point, new DateOnly(2000, 1, 1), null, [new StationLineSpec(green, "GR2", 2)]));
        Assert.Equal("GR2", station.Lines.Single().StationCode);
    }
}

public sealed class PostalAddressTests
{
    [Fact]
    public void Postal_code_must_match_the_country_format() =>
        Assert.Equal("location.postal_code_invalid", Assert.Throws<LocationDomainException>(() =>
            PostalAddress.Create(Make.Singapore(), "12345", "1", "Street", null, Make.Point)).Code);

    [Fact]
    public void Street_is_required_and_optional_parts_become_null()
    {
        var address = PostalAddress.Create(Make.Singapore(), "990 001", " ", "  Synthetic Road ", "", Make.Point);
        Assert.Equal("990001", address.PostalCode);
        Assert.Null(address.Block);
        Assert.Null(address.Building);
        Assert.Equal("Synthetic Road", address.Street);
        Assert.Equal("location.street_required", Assert.Throws<LocationDomainException>(() =>
            PostalAddress.Create(Make.Singapore(), "990001", "1", " ", null, Make.Point)).Code);
    }
}

internal sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}
