using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ShweEain.Location.Application;
using ShweEain.Location.Infrastructure;
using ShweEain.Reference.Application;
using ShweEain.Search.Application;
using ShweEain.Testing;
using NameRecord = ShweEain.Location.Application.NameRecord;

namespace ShweEain.Core.IntegrationTests;

/// <summary>Editing MRT stations, lines, areas and amenities in the portal (FR-ADM-02, ADR-0022), with the runtime database role.</summary>
public sealed partial class AdminApiTests
{
    private const string MasterData = "/admin/v1/master-data";
    private static readonly string Admin = TestTokens.Admin(Guid.CreateVersion7(), ["admin"]);

    [Fact]
    public async Task Staff_see_master_data_and_only_admins_change_it()
    {
        foreach (var role in new[] { "moderator", "support" })
        {
            var token = TestTokens.Admin(Guid.CreateVersion7(), [role]);
            Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, MasterData + "/location", token)).Status);
            Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, MasterData + "/amenities", token)).Status);
            foreach (var path in new[] { "/stations", "/stations/1", "/lines", "/lines/1", "/areas", "/areas/1", "/amenities", "/amenities/1" })
            {
                Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Post, MasterData + path, token, "{}")).Status);
            }
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Get, MasterData + "/location", TestTokens.Create(Guid.CreateVersion7(), ["user"]))).Status);
        var super = TestTokens.Admin(Guid.CreateVersion7(), ["super_admin"]);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Post, MasterData + "/stations", super, "{}")).Status);
    }

    [Fact]
    public async Task A_station_is_added_between_two_others_closed_and_reaches_search_in_order()
    {
        await Created("/lines", """{ "code": "ITM", "transportType": "mrt", "colour": "#0a0b0c", "nameEn": "Test Line", "sortOrder": 90 }""");
        await Created("/stations", Station("IT-MD-A", "Alpha", "IT1", 1));
        await Created("/stations", Station("IT-MD-B", "Bravo", "IT2", 2));

        // The new station takes position 2; Bravo moves on.
        var middle = await Created("/stations", Station("IT-MD-C", "Charlie", "IT9", 2));
        Assert.Contains("other stations moved on by one: 1", middle.GetProperty("summary").GetString(), StringComparison.Ordinal);
        Assert.Equal("IT-MD-A,IT-MD-C,IT-MD-B", await db.ScalarAsync<string>("admin", """
            SELECT string_agg(s.key, ',' ORDER BY sl.sequence) FROM location.transit_station_line sl
            JOIN location.transit_station s ON s.id = sl.station_id JOIN location.transit_line l ON l.id = sl.line_id WHERE l.code = 'ITM'
            """));

        // Close it, with a Myanmar name; the audit log has the old and the new values.
        var id = middle.GetProperty("id").GetInt32();
        var closed = await SendAsync(HttpMethod.Post, $"{MasterData}/stations/{id}", Admin, Station(null, "Charlie", "IT9", 2, my: "ချာလီ", closedOn: "2027-01-01", revision: await RevisionAsync("stations", id)));
        Assert.Equal(HttpStatusCode.OK, closed.Status);
        Assert.Equal("Myanmar name: none → ချာလီ; closed: none → 2027-01-01", closed.Body.GetProperty("summary").GetString());
        var audit = (await SendAsync(HttpMethod.Get, "/admin/v1/audit?target=IT-MD-C", Admin)).Body.GetProperty("items");
        Assert.Equal(["station.changed", "station.created"], audit.EnumerateArray().Select(e => e.GetProperty("action").GetString()));
        Assert.Equal("Myanmar name: none → ချာလီ; closed: none → 2027-01-01", audit[0].GetProperty("details").GetString());

        // Search accepts the events and keeps the newest one, whatever the order.
        var payloads = (await db.ScalarAsync<string[]>("admin", $"SELECT array_agg(payload::text ORDER BY aggregate_version DESC) FROM location.outbox WHERE aggregate_key = 'station:{id}'"))!;
        Assert.Equal(2, payloads.Length);
        using var search = db.CreateSearchHost();
        await using var scope = search.Services.CreateAsyncScope();
        var processor = scope.ServiceProvider.GetRequiredService<LocationEventProcessor>();
        Assert.Equal(IndexOutcome.Applied, await processor.HandleAsync(Encoding.UTF8.GetBytes(payloads[0]), CancellationToken.None));
        Assert.Equal(IndexOutcome.Stale, await processor.HandleAsync(Encoding.UTF8.GetBytes(payloads[1]), CancellationToken.None));
        Assert.Equal("ချာလီ 2027-01-01", await db.ScalarAsync<string>("admin", $"SELECT name_my || ' ' || closed_on FROM search.transit_station WHERE station_id = {id}"));
    }

    [Fact]
    public async Task Mistakes_and_edits_based_on_old_data_are_refused_and_saving_nothing_records_nothing()
    {
        await Created("/lines", """{ "code": "ITR", "transportType": "lrt", "colour": "#0A0B0C", "nameEn": "Rules Line", "sortOrder": 91 }""");
        var id = (await Created("/stations", Station("IT-MD-R", "Romeo", "IR1", 1, line: "ITR"))).GetProperty("id").GetInt32();
        await RefusedAsync(HttpStatusCode.Conflict, "location.key_taken", Station("IT-MD-R", "Again", "IR2", 2, line: "ITR"));
        await RefusedAsync(HttpStatusCode.UnprocessableEntity, "location.station_code_taken", Station("IT-MD-S", "Sierra", "IR1", 2, line: "ITR"));
        await RefusedAsync(HttpStatusCode.UnprocessableEntity, "location.line_not_found", Station("IT-MD-S", "Sierra", "IR2", 2, line: "NOPE"));
        await RefusedAsync(HttpStatusCode.UnprocessableEntity, "location.station_too_far", Station("IT-MD-S", "Sierra", "IR2", 2, line: "ITR", latitude: 3.1));
        await RefusedAsync(HttpStatusCode.UnprocessableEntity, "location.name_characters_invalid", Station("IT-MD-S", "Sier\\u202Era", "IR2", 2, line: "ITR"));
        await RefusedAsync(HttpStatusCode.UnprocessableEntity, "location.station_dates_invalid", Station("IT-MD-S", "Sierra", "IR2", 2, line: "ITR", closedOn: "1999-01-01"));

        var path = $"{MasterData}/stations/{id}";
        var first = await RevisionAsync("stations", id);
        var unchanged = await SendAsync(HttpMethod.Post, path, Admin, Station(null, "Romeo", "IR1", 1, line: "ITR", revision: first));
        Assert.Equal(JsonValueKind.Null, unchanged.Body.GetProperty("summary").ValueKind);
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", "SELECT count(*) FROM admin.audit_log WHERE target_id = 'IT-MD-R'"));

        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, path, Admin, Station(null, "Romeo Two", "IR1", 1, line: "ITR", revision: first))).Status);
        var late = await SendAsync(HttpMethod.Post, path, Admin, Station(null, "Romeo Three", "IR1", 1, line: "ITR", revision: first));
        Assert.Equal((HttpStatusCode.Conflict, "location.changed"), (late.Status, late.Body.GetProperty("code").GetString()));
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Post, path, Admin, Station(null, "Romeo", "IR1", 1, line: "ITR"))).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Post, MasterData + "/stations/999999", Admin, Station(null, "Romeo", "IR1", 1, line: "ITR", revision: 1))).Status);
    }

    [Fact]
    public async Task Areas_and_amenities_are_added_renamed_and_hidden()
    {
        await Created("/areas", """{ "key": "IT-AREA-R", "type": "region", "nameEn": "Test Region" }""");
        var area = (await Created("/areas", """{ "key": "IT-AREA-P", "type": "planning_area", "nameEn": "Test Town", "parentKey": "IT-AREA-R" }""")).GetProperty("id").GetInt32();
        var renamed = await SendAsync(HttpMethod.Post, $"{MasterData}/areas/{area}", Admin, $$"""{ "revision": {{await RevisionAsync("areas", area)}}, "nameEn": "Test Town North", "parentKey": "IT-AREA-R" }""");
        Assert.Equal("English name: Test Town → Test Town North", renamed.Body.GetProperty("summary").GetString());
        var orphan = await SendAsync(HttpMethod.Post, $"{MasterData}/areas/{area}", Admin, $$"""{ "revision": {{await RevisionAsync("areas", area)}}, "nameEn": "Test Town North" }""");
        Assert.Equal("location.area_parent_required", orphan.Body.GetProperty("code").GetString());

        var amenity = (await Created("/amenities", """{ "key": "it_smart_lock", "categoryKey": "home", "nameEn": "Smart lock", "isActive": true, "sortOrder": 9 }""")).GetProperty("id").GetInt32();
        var reference = Factory.Services.CreateScope().ServiceProvider.GetRequiredService<IReferenceData>();
        Assert.True((await reference.GetAmenitiesAsync(CancellationToken.None))[amenity].IsActive);
        var hidden = await SendAsync(HttpMethod.Post, $"{MasterData}/amenities/{amenity}", Admin,
            $$"""{ "revision": {{await RevisionAsync("amenities", amenity, "/amenities")}}, "categoryKey": "home", "nameEn": "Smart lock", "nameMy": "စမတ်သော့", "isActive": false, "sortOrder": 9 }""");
        Assert.Equal("Myanmar name: none → စမတ်သော့; shown: yes → no", hidden.Body.GetProperty("summary").GetString());
        Assert.False((await reference.GetAmenitiesAsync(CancellationToken.None))[amenity].IsActive); // at once in this instance
        // Hidden, it is still named for ads that carry it.
        var listed = (await SendAsync(HttpMethod.Get, "/listings/v1/amenities", null)).Body.GetProperty("groups").EnumerateArray()
            .SelectMany(g => g.GetProperty("amenities").EnumerateArray()).Single(a => a.GetProperty("id").GetInt32() == amenity);
        Assert.False(listed.GetProperty("active").GetBoolean());
    }

    [Fact]
    public async Task An_import_does_not_silently_undo_a_portal_edit()
    {
        var line = new TransitLineRecord("SG", "ITI", "mrt", "#010203", new NameRecord("Import Line"), 92);
        var v1 = new LocationDataset { Dataset = "it-portal-edit", Version = 1, Synthetic = true, TransitLines = [line] };
        await db.ImportAsync(v1, new string('a', 64));
        var id = await db.ScalarAsync<int>("admin", "SELECT id FROM location.transit_line WHERE code = 'ITI'");
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, $"{MasterData}/lines/{id}", Admin,
            $$"""{ "revision": {{await RevisionAsync("lines", id)}}, "transportType": "mrt", "colour": "#010203", "nameEn": "Corrected Line", "sortOrder": 92 }""")).Status);

        var v2 = v1 with { Version = 2 };
        var refused = await Assert.ThrowsAsync<DatasetValidationException>(() => db.ImportAsync(v2, new string('b', 64)));
        Assert.Contains("'ITI' was changed in the admin portal", Assert.Single(refused.Errors), StringComparison.Ordinal);
        Assert.Equal("Corrected Line", await db.ScalarAsync<string>("admin", "SELECT name_en FROM location.transit_line WHERE code = 'ITI'"));

        await using var context = db.CreateOwnerContext();
        var importer = new LocationDatasetImporter(context, new FixedClock(DatabaseFixture.Now));
        Assert.Equal(1, (await importer.ImportAsync(v2, new string('b', 64), overwriteEdits: true, CancellationToken.None)).TransitLines.Updated);
        Assert.Equal("Import Line", await db.ScalarAsync<string>("admin", "SELECT name_en FROM location.transit_line WHERE code = 'ITI' AND edited_at IS NULL"));
        await Assert.ThrowsAsync<DatasetValidationException>(() => db.ImportAsync(v1 with { Dataset = "admin-portal" }, new string('c', 64)));
    }

    [Theory]
    [InlineData("DELETE FROM location.transit_station")]
    [InlineData("UPDATE location.transit_station SET key = key")]
    [InlineData("UPDATE location.postal_lookup SET street = street")]
    [InlineData("DELETE FROM reference.amenity")]
    [InlineData("UPDATE reference.regulatory_rule SET value = value")]
    [InlineData("UPDATE reference.import_run SET summary = summary")]
    public async Task The_runtime_role_gets_no_more_than_the_portal_needs(string sql)
    {
        var ex = await Assert.ThrowsAsync<PostgresException>(() => db.ScalarAsync<object>("shweeain_core", sql));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
    }

    private async Task<JsonElement> Created(string path, string json)
    {
        var response = await SendAsync(HttpMethod.Post, MasterData + path, Admin, json);
        Assert.True(response.Status == HttpStatusCode.OK, response.Body.ToString());
        return response.Body;
    }

    private async Task RefusedAsync(HttpStatusCode status, string code, string json)
    {
        var response = await SendAsync(HttpMethod.Post, MasterData + "/stations", Admin, json);
        Assert.Equal((status, code), (response.Status, response.Body.GetProperty("code").GetString()));
    }

    private async Task<long> RevisionAsync(string list, int id, string path = "/location") =>
        (await SendAsync(HttpMethod.Get, MasterData + path, Admin)).Body.GetProperty(list).EnumerateArray()
            .Single(x => x.GetProperty("id").GetInt32() == id).GetProperty("revision").GetInt64();

    private static string Station(string? key, string name, string code, int sequence, string line = "ITM", string? my = null, string? closedOn = null, double latitude = 1.38, long? revision = null) =>
        $$"""
        { {{(key is null ? "" : $"\"key\": \"{key}\", ")}}{{(revision is null ? "" : $"\"revision\": {revision}, ")}}"nameEn": "{{name}}", "nameMy": {{(my is null ? "null" : $"\"{my}\"")}},
          "latitude": {{latitude.ToString(System.Globalization.CultureInfo.InvariantCulture)}}, "longitude": 103.74, "openedOn": "2000-01-01", "closedOn": {{(closedOn is null ? "null" : $"\"{closedOn}\"")}},
          "lines": [ { "lineCode": "{{line}}", "stationCode": "{{code}}", "sequence": {{sequence}} } ] }
        """;
}
