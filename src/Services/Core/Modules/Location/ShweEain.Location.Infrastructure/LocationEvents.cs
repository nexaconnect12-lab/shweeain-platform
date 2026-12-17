using System.Text.Json;
using ShweEain.Location.Domain;
using ShweEain.Location.Infrastructure.Persistence;

namespace ShweEain.Location.Infrastructure;

/// <summary>
/// Master-data integration events on <c>location.events</c> (DOMAIN_EVENTS.md §4). Each event carries the record's
/// full current state ("state, not deltas"), so a consumer only needs the newest version per aggregate. Postal events
/// carry the point and area only, never the street address.
/// </summary>
internal static class LocationEvents
{
    public const string AreaChangedType = "location.area_changed";
    public const string LineChangedType = "location.transit_line_changed";
    public const string StationChangedType = "location.transit_station_changed";
    public const string PostalChangedType = "location.postal_address_changed";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static LocationOutboxMessage AreaChanged(Area area, long version, DateTimeOffset at) =>
        Envelope(AreaChangedType, $"area:{area.Id}", area.CountryCode, version, at, new
        {
            AreaId = area.Id,
            area.Key,
            Type = EnumText.ToText(area.Type),
            ParentId = area.Parent?.Id ?? area.ParentId,
            Name = Name(area.Name),
        });

    public static LocationOutboxMessage LineChanged(TransitLine line, long version, DateTimeOffset at) =>
        Envelope(LineChangedType, $"line:{line.CountryCode}:{line.Code}", line.CountryCode, version, at, new
        {
            LineId = line.Id,
            line.Code,
            TransportType = EnumText.ToText(line.TransportType),
            line.Colour,
            Name = Name(line.Name),
            line.SortOrder,
        });

    public static LocationOutboxMessage StationChanged(TransitStation station, long version, DateTimeOffset at) =>
        Envelope(StationChangedType, $"station:{station.Id}", station.CountryCode, version, at, new
        {
            StationId = station.Id,
            station.Key,
            Name = Name(station.Name),
            Point = new { station.Location.Latitude, station.Location.Longitude },
            station.OpenedOn,
            station.ClosedOn,
            Lines = station.Lines.OrderBy(l => l.Line.SortOrder).Select(l => new { LineCode = l.Line.Code, l.StationCode, l.Sequence }).ToList(),
        });

    public static LocationOutboxMessage PostalAddressChanged(PostalAddress address, long version, DateTimeOffset at) =>
        Envelope(PostalChangedType, $"postal:{address.CountryCode}:{address.PostalCode}", address.CountryCode, version, at, new
        {
            address.PostalCode,
            Point = new { address.Location.Latitude, address.Location.Longitude },
            AreaId = address.Area?.Id ?? address.AreaId,
        });

    private static object Name(LocalizedName name) => new { name.En, name.My };

    private static LocationOutboxMessage Envelope(string type, string aggregateKey, string country, long version, DateTimeOffset at, object data)
    {
        var id = Guid.CreateVersion7(at);
        var payload = JsonSerializer.Serialize(new
        {
            EventId = id,
            EventType = type,
            EventVersion = 1,
            OccurredAt = at,
            AggregateId = aggregateKey,
            AggregateVersion = version,
            CorrelationId = (string?)null,
            CountryCode = country,
            Priority = "normal",
            Data = data,
        }, Json);
        return new LocationOutboxMessage(id, type, 1, aggregateKey, version, payload, at);
    }
}
