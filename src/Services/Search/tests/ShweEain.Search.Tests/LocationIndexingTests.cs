using System.Text.Json;
using ShweEain.Search.Application;

namespace ShweEain.Search.Tests;

public sealed class LocationIndexingTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static byte[] Envelope(string type, string aggregateId, object data, string country = "SG", long version = 3, int eventVersion = 1) =>
        JsonSerializer.SerializeToUtf8Bytes(new
        {
            EventId = Guid.CreateVersion7(), EventType = type, EventVersion = eventVersion, OccurredAt = DateTimeOffset.UnixEpoch,
            AggregateId = aggregateId, AggregateVersion = version, CorrelationId = (string?)null, CountryCode = country, Priority = "normal", Data = data,
        }, Web);

    private static object Station(int id = 5, string code = "RD5", double latitude = 1.3) => new
    {
        StationId = id, Key = "SYN-STN-OLIVE", Name = new { En = "Olive", My = (string?)null }, Point = new { Latitude = latitude, Longitude = 103.7 },
        OpenedOn = "1999-11-01", ClosedOn = (string?)null, Lines = new[] { new { LineCode = "RDL", StationCode = code, Sequence = 5 } },
    };

    [Fact]
    public async Task Valid_events_reach_the_writer_with_their_version()
    {
        var writer = new FakeWriter();
        var processor = new LocationEventProcessor(writer);
        await processor.HandleAsync(Envelope(LocationEventProcessor.AreaChanged, "area:4", new { AreaId = 4, Key = "SYN-D01", Type = "district", ParentId = 3, Name = new { En = "District", My = "ခရိုင်" } }), CancellationToken.None);
        await processor.HandleAsync(Envelope(LocationEventProcessor.LineChanged, "line:SG:RDL", new { LineId = 1, Code = "RDL", TransportType = "mrt", Colour = "#D42E12", Name = new { En = "Red", My = (string?)null }, SortOrder = 1 }), CancellationToken.None);
        await processor.HandleAsync(Envelope(LocationEventProcessor.StationChanged, "station:5", Station()), CancellationToken.None);
        await processor.HandleAsync(Envelope(LocationEventProcessor.PostalChanged, "postal:SG:990001", new { PostalCode = "990001", Point = new { Latitude = 1.3, Longitude = 103.76 }, AreaId = 4 }), CancellationToken.None);

        Assert.Equal(["area:3", "line:3", "station:3", "postal:3"], writer.Calls);

        // Myanmar names may contain zero-width joiners.
        await processor.HandleAsync(Envelope(LocationEventProcessor.AreaChanged, "area:4", new { AreaId = 4, Key = "SYN-D01", Type = "district", ParentId = 3, Name = new { En = "District", My = "ကြ\u200Cည့်" } }), CancellationToken.None);
        Assert.Equal(5, writer.Calls.Count);
    }

    [Fact]
    public async Task Unknown_types_and_versions_are_ignored()
    {
        var processor = new LocationEventProcessor(new FakeWriter());
        Assert.Equal(IndexOutcome.Ignored, await processor.HandleAsync(Envelope("location.country_changed", "country:SG", new { }), CancellationToken.None));
        Assert.Equal(IndexOutcome.Ignored, await processor.HandleAsync(Envelope(LocationEventProcessor.StationChanged, "station:5", Station(), eventVersion: 2), CancellationToken.None));
    }

    public static TheoryData<string> InvalidEvents() => new()
    {
        "not json",
        Encode(Envelope(LocationEventProcessor.StationChanged, "station:6", Station())),
        Encode(Envelope(LocationEventProcessor.StationChanged, "station:5", Station(code: "RD-5"))),
        Encode(Envelope(LocationEventProcessor.StationChanged, "station:5", Station(latitude: 95))),
        Encode(Envelope(LocationEventProcessor.StationChanged, "station:5", Station(), country: "sg")),
        Encode(Envelope(LocationEventProcessor.StationChanged, "station:5", Station(), version: 0)),
        Encode(Envelope(LocationEventProcessor.AreaChanged, "area:4", new { AreaId = 4, Key = "SYN-D01", Type = "suburb", ParentId = (int?)null, Name = new { En = "X", My = (string?)null } })),
        Encode(Envelope(LocationEventProcessor.AreaChanged, "area:4", new { AreaId = 4, Key = "SYN-D01", Type = "district", ParentId = 4, Name = new { En = "X", My = (string?)null } })),
        Encode(Envelope(LocationEventProcessor.LineChanged, "line:SG:RDL", new { LineId = 1, Code = "RDL", TransportType = "mrt", Colour = "red", Name = new { En = "Red", My = (string?)null }, SortOrder = 1 })),
        Encode(Envelope(LocationEventProcessor.LineChanged, "line:SG:RDL", new { LineId = 1, Code = "RDL", TransportType = "mrt", Colour = "#D42E12", Name = new { En = "Red\u202ELine", My = (string?)null }, SortOrder = 1 })),
        Encode(Envelope(LocationEventProcessor.PostalChanged, "postal:SG:990001", new { PostalCode = "990 001", Point = new { Latitude = 1.3, Longitude = 103.76 }, AreaId = (int?)null })),
        Encode(Envelope(LocationEventProcessor.PostalChanged, "postal:SG:990001", new { PostalCode = "990001", Point = (object?)null, AreaId = (int?)null })),
    };

    [Theory]
    [MemberData(nameof(InvalidEvents))]
    public async Task Malformed_or_inconsistent_events_are_invalid(string body)
    {
        var processor = new LocationEventProcessor(new FakeWriter());
        await Assert.ThrowsAsync<InvalidLocationEventException>(() => processor.HandleAsync(System.Text.Encoding.UTF8.GetBytes(body), CancellationToken.None));
    }

    private static string Encode(byte[] bytes) => System.Text.Encoding.UTF8.GetString(bytes);

    private sealed class FakeWriter : ILocationIndexWriter
    {
        public List<string> Calls { get; } = [];

        public Task<IndexOutcome> UpsertAreaAsync(string countryCode, AreaContract area, long version, CancellationToken cancellationToken) => Record("area", version);

        public Task<IndexOutcome> UpsertLineAsync(string countryCode, TransitLineContract line, long version, CancellationToken cancellationToken) => Record("line", version);

        public Task<IndexOutcome> UpsertStationAsync(string countryCode, TransitStationContract station, long version, CancellationToken cancellationToken) => Record("station", version);

        public Task<IndexOutcome> UpsertPostalPointAsync(string countryCode, PostalPointContract postal, long version, CancellationToken cancellationToken) => Record("postal", version);

        private Task<IndexOutcome> Record(string kind, long version)
        {
            Calls.Add($"{kind}:{version}");
            return Task.FromResult(IndexOutcome.Applied);
        }
    }
}
