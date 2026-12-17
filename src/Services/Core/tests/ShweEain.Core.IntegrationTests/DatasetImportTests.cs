using System.Text;
using ShweEain.Location.Application;
using ShweEain.Location.Infrastructure;

namespace ShweEain.Core.IntegrationTests;

/// <summary>Versioned, idempotent import (MRT_SEARCH_DESIGN.md §1). Test datasets use their own names, keys and lines
/// far from the synthetic postal codes, so they do not affect other tests.</summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class DatasetImportTests(DatabaseFixture db)
{
    [Fact]
    public void Initial_import_adds_every_record()
    {
        var r = db.InitialImport;
        Assert.Equal(ImportStatus.Applied, r.Status);
        Assert.Equal(new ImportCounts(1, 0, 0), r.Countries);
        Assert.Equal(new ImportCounts(6, 0, 0), r.Areas);
        Assert.Equal(new ImportCounts(4, 0, 0), r.TransitLines);
        Assert.Equal(new ImportCounts(20, 0, 0), r.TransitStations);
        Assert.Equal(new ImportCounts(5, 0, 0), r.PostalAddresses);
    }

    [Fact]
    public async Task Interchanges_are_one_station_with_several_lines()
    {
        Assert.Equal(4L, await db.ScalarAsync<long>("admin",
            "SELECT count(*) FROM (SELECT station_id FROM location.transit_station_line GROUP BY station_id HAVING count(*) > 1) x"));
        Assert.Equal("RD4,GR4", await db.ScalarAsync<string>("admin", """
            SELECT string_agg(sl.station_code, ',' ORDER BY l.sort_order)
            FROM location.transit_station s
            JOIN location.transit_station_line sl ON sl.station_id = s.id
            JOIN location.transit_line l ON l.id = sl.line_id
            WHERE s.key = 'SYN-STN-CENTRAL'
            """));
    }

    [Fact]
    public async Task Postal_addresses_name_their_area_and_every_imported_record_has_an_event()
    {
        Assert.Equal("SYN-HARBOURSIDE", await db.ScalarAsync<string>("admin",
            "SELECT a.key FROM location.postal_lookup p JOIN location.area a ON a.id = p.area_id WHERE p.postal_code = '990002'"));
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", "SELECT count(*) FROM location.postal_lookup WHERE area_id IS NULL AND postal_code LIKE '99000_'"));

        var run = await db.ScalarAsync<long>("admin", "SELECT id::bigint FROM location.import_run WHERE dataset = 'synthetic-location'");
        Assert.Equal("location.area_changed:6,location.postal_address_changed:5,location.transit_line_changed:4,location.transit_station_changed:20",
            await db.ScalarAsync<string>("admin", $"""
                SELECT string_agg(event_type || ':' || n, ',' ORDER BY event_type)
                FROM (SELECT event_type, count(DISTINCT aggregate_key) AS n FROM location.outbox WHERE aggregate_version = {run} GROUP BY event_type) x
                """));
        // The postal event carries the point and area only: never the street, block or building.
        var payload = await db.ScalarAsync<string>("admin", $"SELECT payload::text FROM location.outbox WHERE aggregate_key = 'postal:SG:990002' AND aggregate_version = {run} LIMIT 1");
        Assert.Contains("\"areaId\"", payload, StringComparison.Ordinal);
        Assert.DoesNotContain("street", payload, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("block", payload, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("building", payload, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Later_imports_publish_only_changed_records_and_republish_covers_everything()
    {
        const string name = "it-events";
        await db.ImportAsync(Dataset(name, 1, [Line("TEL")], [Station("TST-EV-A", "TEL", "TE1", 1), Station("TST-EV-B", "TEL", "TE2", 2)]), Checksum("ev1"));
        await db.ImportAsync(Dataset(name, 2, [Line("TEL")], [Station("TST-EV-A", "TEL", "TE1", 1, name: "Renamed"), Station("TST-EV-B", "TEL", "TE2", 2)]), Checksum("ev2"));
        var v2 = await db.ScalarAsync<long>("admin", $"SELECT id::bigint FROM location.import_run WHERE dataset = '{name}' AND version = 2");
        Assert.Equal("station:", await db.ScalarAsync<string>("admin", $"SELECT string_agg(split_part(aggregate_key, ':', 1) || ':', ',') FROM location.outbox WHERE aggregate_version = {v2}"));

        await using var context = db.CreateOwnerContext();
        var republished = await new LocationDatasetImporter(context, new FixedClock(DatabaseFixture.Now)).RepublishAllAsync(CancellationToken.None);
        var all = await db.ScalarAsync<long>("admin", """
            SELECT (SELECT count(*) FROM location.area) + (SELECT count(*) FROM location.transit_line)
                 + (SELECT count(*) FROM location.transit_station) + (SELECT count(*) FROM location.postal_lookup)
            """);
        Assert.Equal(all, republished);
    }

    [Fact]
    public async Task A_postal_address_with_an_unknown_area_is_rejected()
    {
        var dataset = new LocationDataset
        {
            Dataset = "it-postal-area", Version = 1, Synthetic = true,
            PostalAddresses = [new PostalAddressRecord("SG", "998801", "Synthetic Street", 1.30, 103.80, AreaKey: "SYN-NOWHERE")],
        };
        var error = await Assert.ThrowsAsync<DatasetValidationException>(() => db.ImportAsync(dataset, Checksum("postal-area")));
        Assert.Contains("SYN-NOWHERE", string.Join(" ", error.Errors), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Importing_the_same_file_again_changes_nothing()
    {
        var (dataset, checksum) = await LocationDatasetFile.ReadAsync(DatabaseFixture.DatasetPath, CancellationToken.None);

        var again = await db.ImportAsync(dataset, checksum);

        Assert.Equal(ImportStatus.AlreadyApplied, again.Status);
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", "SELECT count(*) FROM location.import_run WHERE dataset = 'synthetic-location'"));
    }

    [Fact]
    public async Task New_versions_update_in_place_and_versions_cannot_be_rewritten_or_go_back()
    {
        const string name = "it-versioning";
        var v1 = Dataset(name, 1, [Line("TVL")], [Station("TST-V1-A", "TVL", "TV1", 1)]);
        var v1Result = await db.ImportAsync(v1, Checksum("v1"));
        Assert.Equal(new ImportCounts(1, 0, 0), v1Result.TransitLines);
        Assert.Equal(new ImportCounts(1, 0, 0), v1Result.TransitStations);

        // Same version, different content: rejected.
        var rewrite = Dataset(name, 1, [Line("TVL")], [Station("TST-V1-A", "TVL", "TV1", 1, name: "Renamed")]);
        var rejected = await Assert.ThrowsAsync<DatasetValidationException>(() => db.ImportAsync(rewrite, Checksum("v1-rewrite")));
        Assert.Contains("already applied with different content", rejected.Errors.Single(), StringComparison.Ordinal);

        // Version 2: station retired with closedOn, one station added, line unchanged.
        var v2 = Dataset(name, 2, [Line("TVL")],
            [Station("TST-V1-A", "TVL", "TV1", 1, closedOn: new DateOnly(2026, 1, 1)), Station("TST-V2-B", "TVL", "TV2", 2)]);
        var v2Result = await db.ImportAsync(v2, Checksum("v2"));
        Assert.Equal(new ImportCounts(0, 0, 1), v2Result.TransitLines);
        Assert.Equal(new ImportCounts(1, 1, 0), v2Result.TransitStations);
        Assert.Equal("2026-01-01", await db.ScalarAsync<string>("admin", "SELECT closed_on::text FROM location.transit_station WHERE key = 'TST-V1-A'"));

        // Re-running v1 (identical checksum) is a no-op; an older version with new content is rejected.
        Assert.Equal(ImportStatus.AlreadyApplied, (await db.ImportAsync(v1, Checksum("v1"))).Status);
        await db.ImportAsync(Dataset(name, 5, [Line("TVL")], []), Checksum("v5"));
        var older = await Assert.ThrowsAsync<DatasetValidationException>(() => db.ImportAsync(Dataset(name, 4, [Line("TVL")], []), Checksum("v4")));
        Assert.Contains("is older", older.Errors.Single(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_invalid_dataset_writes_nothing()
    {
        var dataset = Dataset("it-invalid", 1, [Line("TIX")], [Station("TST-INV-A", "ZZZ", "ZZ1", 1)]);

        var ex = await Assert.ThrowsAsync<DatasetValidationException>(() => db.ImportAsync(dataset, Checksum("invalid")));

        Assert.Contains(ex.Errors, e => e.StartsWith("transitStations[0]: line 'ZZZ' not found", StringComparison.Ordinal));
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", "SELECT count(*) FROM location.transit_line WHERE code = 'TIX'"));
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", "SELECT count(*) FROM location.import_run WHERE dataset = 'it-invalid'"));
    }

    [Fact]
    public async Task Station_codes_and_sequences_must_be_unique_within_a_line()
    {
        var dataset = Dataset("it-duplicates", 1, [Line("TDL")],
            [Station("TST-DUP-A", "TDL", "TD1", 1), Station("TST-DUP-B", "TDL", "TD1", 1)]);

        var ex = await Assert.ThrowsAsync<DatasetValidationException>(() => db.ImportAsync(dataset, Checksum("duplicates")));

        Assert.Contains(ex.Errors, e => e.Contains("station code TD1 on line TDL", StringComparison.Ordinal));
        Assert.Contains(ex.Errors, e => e.Contains("sequence 1 on line TDL", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Domain_errors_name_the_record()
    {
        var dataset = Dataset("it-domain", 1, [Line("TDM")], [Station("TST-DOM-A", "TDM", "BAD-CODE", 1)]);

        var ex = await Assert.ThrowsAsync<DatasetValidationException>(() => db.ImportAsync(dataset, Checksum("domain")));

        Assert.Contains(ex.Errors, e => e.StartsWith("transitStations[0]: location.station_code_invalid", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("latitude")]
    [InlineData("openedOn")]
    public void Missing_required_fields_are_rejected_not_defaulted(string omitted)
    {
        var station = new Dictionary<string, object?>
        {
            ["key"] = "TST-MISS-A", ["countryCode"] = "SG", ["name"] = new { en = "Missing" },
            ["latitude"] = 1.44, ["longitude"] = 103.9, ["openedOn"] = "2000-01-01",
            ["lines"] = new[] { new { lineCode = "TML", stationCode = "TM1", sequence = 1 } },
        };
        station.Remove(omitted);
        var json = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new { dataset = "it-missing", version = 1, synthetic = true, transitStations = new[] { station } });

        var ex = Assert.Throws<DatasetValidationException>(() => LocationDatasetFile.Parse(json));
        Assert.Contains(omitted, ex.Errors.Single(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Optional_fields_may_be_omitted()
    {
        var json = """
            { "dataset": "it-optional", "version": 1, "synthetic": true,
              "postalAddresses": [ { "countryCode": "SG", "postalCode": "990801", "street": "Synthetic Optional Road", "latitude": 1.45, "longitude": 103.96 } ] }
            """u8.ToArray();
        var (dataset, checksum) = LocationDatasetFile.Parse(json);

        Assert.Equal(new ImportCounts(1, 0, 0), (await db.ImportAsync(dataset, checksum)).PostalAddresses);
    }

    [Fact]
    public async Task Postal_codes_written_differently_update_the_same_record()
    {
        var v1 = Dataset("it-postal", 1, [], []) with { PostalAddresses = [new("SG", "990901", "Synthetic First Road", 1.45, 103.97)] };
        var v2 = Dataset("it-postal", 2, [], []) with { PostalAddresses = [new("SG", " 990 901 ", "Synthetic Second Road", 1.45, 103.97)] };

        await db.ImportAsync(v1, Checksum("postal-v1"));
        var result = await db.ImportAsync(v2, Checksum("postal-v2"));

        Assert.Equal(new ImportCounts(0, 1, 0), result.PostalAddresses);
        Assert.Equal("Synthetic Second Road", await db.ScalarAsync<string>("admin", "SELECT street FROM location.postal_lookup WHERE postal_code = '990901'"));
    }

    [Fact]
    public async Task Station_codes_and_sequences_can_be_swapped_and_shifted()
    {
        const string name = "it-swap";
        await db.ImportAsync(Dataset(name, 1, [Line("TSW")], [Station("TST-SW-A", "TSW", "TW1", 1), Station("TST-SW-B", "TSW", "TW2", 2)]), Checksum("swap-v1"));

        // Swap A and B (unique only once both rows are written: deferred constraints).
        var swapped = await db.ImportAsync(Dataset(name, 2, [Line("TSW")], [Station("TST-SW-A", "TSW", "TW2", 2), Station("TST-SW-B", "TSW", "TW1", 1)]), Checksum("swap-v2"));
        Assert.Equal(new ImportCounts(0, 2, 0), swapped.TransitStations);

        // Insert C at the start and shift the others.
        await db.ImportAsync(Dataset(name, 3, [Line("TSW")],
            [Station("TST-SW-C", "TSW", "TW1", 1), Station("TST-SW-B", "TSW", "TW2", 2), Station("TST-SW-A", "TSW", "TW3", 3)]), Checksum("swap-v3"));

        Assert.Equal("TST-SW-C:TW1,TST-SW-B:TW2,TST-SW-A:TW3", await db.ScalarAsync<string>("admin", """
            SELECT string_agg(s.key || ':' || sl.station_code, ',' ORDER BY sl.sequence)
            FROM location.transit_station_line sl
            JOIN location.transit_station s ON s.id = sl.station_id
            JOIN location.transit_line l ON l.id = sl.line_id
            WHERE l.code = 'TSW'
            """));
    }

    [Fact]
    public async Task Area_type_changes_cannot_break_the_hierarchy()
    {
        const string name = "it-hierarchy";
        await db.ImportAsync(Dataset(name, 1, [], []) with
        {
            Areas = [Area("TST-H-R", "region"), Area("TST-H-P", "planning_area", "TST-H-R"), Area("TST-H-D", "district", "TST-H-P")],
        }, Checksum("hierarchy-v1"));

        // TST-H-P becomes a district while its existing child TST-H-D (not in this file) is a district too.
        var ex = await Assert.ThrowsAsync<DatasetValidationException>(() => db.ImportAsync(
            Dataset(name, 2, [], []) with { Areas = [Area("TST-H-P", "district", "TST-H-R")] }, Checksum("hierarchy-v2")));

        Assert.Contains(ex.Errors, e => e.StartsWith("areas: 'TST-H-D' (district) is not narrower than its parent 'TST-H-P'", StringComparison.Ordinal));
        Assert.Equal("planning_area", await db.ScalarAsync<string>("admin", "SELECT type FROM location.area WHERE key = 'TST-H-P'"));
    }

    [Fact]
    public async Task An_area_can_move_to_a_parent_added_in_the_same_version()
    {
        const string name = "it-move";
        await db.ImportAsync(Dataset(name, 1, [], []) with { Areas = [Area("TST-M-R1", "region"), Area("TST-M-P", "planning_area", "TST-M-R1")] }, Checksum("move-v1"));

        var result = await db.ImportAsync(Dataset(name, 2, [], []) with { Areas = [Area("TST-M-R2", "region"), Area("TST-M-P", "planning_area", "TST-M-R2")] }, Checksum("move-v2"));

        Assert.Equal(new ImportCounts(1, 1, 0), result.Areas);
        Assert.Equal("TST-M-R2", await db.ScalarAsync<string>("admin",
            "SELECT p.key FROM location.area a JOIN location.area p ON p.id = a.parent_id WHERE a.key = 'TST-M-P'"));
    }

    [Fact]
    public void Unknown_fields_in_the_file_are_rejected()
    {
        var json = """{ "dataset": "x", "version": 1, "synthetic": true, "colour": "typo" }""";
        var ex = Assert.Throws<DatasetValidationException>(() => LocationDatasetFile.Parse(Encoding.UTF8.GetBytes(json)));
        Assert.StartsWith("Invalid JSON", ex.Errors.Single(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Real_data_must_name_its_source()
    {
        var dataset = Dataset("it-real", 1, [], []) with { Synthetic = false, Source = null };
        var ex = await Assert.ThrowsAsync<DatasetValidationException>(() => db.ImportAsync(dataset, Checksum("real")));
        Assert.Contains(ex.Errors, e => e.StartsWith("source:", StringComparison.Ordinal));
    }

    private static LocationDataset Dataset(string name, int version, IReadOnlyList<TransitLineRecord> lines, IReadOnlyList<TransitStationRecord> stations) =>
        new() { Dataset = name, Version = version, Synthetic = true, TransitLines = lines, TransitStations = stations };

    private static AreaRecord Area(string key, string type, string? parent = null) => new(key, "SG", type, new NameRecord(key), parent);

    private static TransitLineRecord Line(string code) => new("SG", code, "mrt", "#123456", new NameRecord($"Test {code}", null), 90);

    // Far north-east of every synthetic postal code (outside the 2 km nearby radius).
    private static TransitStationRecord Station(string key, string line, string code, int sequence, string name = "Test station", DateOnly? closedOn = null) =>
        new(key, "SG", new NameRecord(name), 1.44, 103.95 + (sequence * 0.001), new DateOnly(2000, 1, 1),
            [new StationLineRecord(line, code, sequence)], closedOn);

    private static string Checksum(string seed) =>
        Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(seed)));
}
