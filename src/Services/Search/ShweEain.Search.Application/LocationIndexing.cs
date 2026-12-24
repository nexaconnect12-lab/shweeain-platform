using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace ShweEain.Search.Application;

// Consumer-side contract of the location master-data events (DOMAIN_EVENTS.md §4, "as built" Phase 08). Search keeps
// its own copy of areas, lines, stations and postal points, so it never calls Location at query time (R-06).

public sealed record LocationEventEnvelope(
    Guid EventId,
    string EventType,
    int EventVersion,
    DateTimeOffset OccurredAt,
    string AggregateId,
    long AggregateVersion,
    string? CorrelationId,
    string CountryCode,
    string Priority,
    JsonElement Data);

public sealed record NameContract(string En, string? My);

public sealed record GeoContract(double Latitude, double Longitude);

public sealed record AreaContract(int AreaId, string Key, string Type, int? ParentId, NameContract Name);

public sealed record TransitLineContract(int LineId, string Code, string TransportType, string Colour, NameContract Name, int SortOrder);

public sealed record StationLineContract(string LineCode, string StationCode, int Sequence);

public sealed record TransitStationContract(
    int StationId,
    string Key,
    NameContract Name,
    GeoContract Point,
    DateOnly OpenedOn,
    DateOnly? ClosedOn,
    IReadOnlyList<StationLineContract> Lines);

public sealed record PostalPointContract(string PostalCode, GeoContract Point, int? AreaId);

/// <summary>Writes replicated location records; each write applies only if its version is newer than the stored one.</summary>
public interface ILocationIndexWriter
{
    Task<IndexOutcome> UpsertAreaAsync(string countryCode, AreaContract area, long version, CancellationToken cancellationToken);

    Task<IndexOutcome> UpsertLineAsync(string countryCode, TransitLineContract line, long version, CancellationToken cancellationToken);

    /// <summary>Also replaces the station's line memberships and recomputes its listing distances.</summary>
    Task<IndexOutcome> UpsertStationAsync(string countryCode, TransitStationContract station, long version, CancellationToken cancellationToken);

    /// <summary>Also moves listings with this postal code to the new area.</summary>
    Task<IndexOutcome> UpsertPostalPointAsync(string countryCode, PostalPointContract postal, long version, CancellationToken cancellationToken);
}

/// <summary>A location event that can never be applied (malformed, unknown values); it is dead-lettered at once.</summary>
public sealed class InvalidLocationEventException : Exception
{
    public InvalidLocationEventException()
    {
    }

    public InvalidLocationEventException(string message)
        : base(message)
    {
    }

    public InvalidLocationEventException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Validates and applies one location event.</summary>
public sealed partial class LocationEventProcessor(ILocationIndexWriter writer)
{
    public const string AreaChanged = "location.area_changed";
    public const string LineChanged = "location.transit_line_changed";
    public const string StationChanged = "location.transit_station_changed";
    public const string PostalChanged = "location.postal_address_changed";

    public static readonly IReadOnlySet<string> Events = new HashSet<string>(StringComparer.Ordinal) { AreaChanged, LineChanged, StationChanged, PostalChanged };

    private static readonly HashSet<string> AreaTypes = new HashSet<string>(StringComparer.Ordinal) { "region", "planning_area", "district" };
    private static readonly HashSet<string> TransportTypes = new HashSet<string>(StringComparer.Ordinal) { "mrt", "lrt" };

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    public async Task<IndexOutcome> HandleAsync(ReadOnlyMemory<byte> body, CancellationToken cancellationToken)
    {
        LocationEventEnvelope envelope;
        try
        {
            envelope = JsonSerializer.Deserialize<LocationEventEnvelope>(body.Span, Json) ?? throw new InvalidLocationEventException("Empty message.");
        }
        catch (JsonException ex)
        {
            throw new InvalidLocationEventException("Not a location event envelope.", ex);
        }

        if (!Events.Contains(envelope.EventType) || envelope.EventVersion != 1)
        {
            return IndexOutcome.Ignored;
        }

        Check(CountryCode().IsMatch(envelope.CountryCode), "countryCode");
        Check(envelope.AggregateVersion > 0, "aggregateVersion");
        var country = envelope.CountryCode;
        var version = envelope.AggregateVersion;
        switch (envelope.EventType)
        {
            case AreaChanged:
                var area = Data<AreaContract>(envelope);
                Check(area.AreaId > 0 && area.ParentId is null or > 0 && area.ParentId != area.AreaId, "areaId");
                Check(AreaTypes.Contains(area.Type), "type");
                CheckKey(area.Key);
                CheckName(area.Name);
                Check(envelope.AggregateId == $"area:{area.AreaId}", "aggregateId");
                return await writer.UpsertAreaAsync(country, area, version, cancellationToken).ConfigureAwait(false);

            case LineChanged:
                var line = Data<TransitLineContract>(envelope);
                Check(line.LineId > 0, "lineId");
                Check(LineCode().IsMatch(line.Code), "code");
                Check(TransportTypes.Contains(line.TransportType), "transportType");
                Check(Colour().IsMatch(line.Colour), "colour");
                CheckName(line.Name);
                Check(envelope.AggregateId == $"line:{country}:{line.Code}", "aggregateId");
                return await writer.UpsertLineAsync(country, line, version, cancellationToken).ConfigureAwait(false);

            case StationChanged:
                var station = Data<TransitStationContract>(envelope);
                Check(station.StationId > 0, "stationId");
                CheckKey(station.Key);
                CheckName(station.Name);
                CheckPoint(station.Point);
                Check(station.ClosedOn is null || station.ClosedOn > station.OpenedOn, "closedOn");
                Check(station.Lines.Count is > 0 and <= 10, "lines");
                Check(station.Lines.All(l => LineCode().IsMatch(l.LineCode) && StationCode().IsMatch(l.StationCode) && l.Sequence >= 1), "lines");
                Check(station.Lines.Select(l => l.LineCode).Distinct(StringComparer.Ordinal).Count() == station.Lines.Count, "lines");
                Check(envelope.AggregateId == $"station:{station.StationId}", "aggregateId");
                return await writer.UpsertStationAsync(country, station, version, cancellationToken).ConfigureAwait(false);

            default:
                var postal = Data<PostalPointContract>(envelope);
                Check(PostalCode().IsMatch(postal.PostalCode), "postalCode");
                CheckPoint(postal.Point);
                Check(postal.AreaId is null or > 0, "areaId");
                Check(envelope.AggregateId == $"postal:{country}:{postal.PostalCode}", "aggregateId");
                return await writer.UpsertPostalPointAsync(country, postal, version, cancellationToken).ConfigureAwait(false);
        }
    }

    private static T Data<T>(LocationEventEnvelope envelope)
    {
        try
        {
            return envelope.Data.Deserialize<T>(Json) ?? throw new InvalidLocationEventException("Missing data.");
        }
        catch (JsonException ex)
        {
            throw new InvalidLocationEventException($"Malformed data for {envelope.EventType}.", ex);
        }
    }

    /// <summary>Names reach public responses: no control or format characters (bidi overrides, T-25). ZWJ/ZWNJ stay allowed for Myanmar script.</summary>
    private static void CheckName(NameContract name) =>
        Check(name.En.Length is > 0 and <= 120 && (name.My is null || name.My.Length <= 120) && IsPlainText(name.En) && (name.My is null || IsPlainText(name.My)), "name");

    private static bool IsPlainText(string text) =>
        !string.IsNullOrWhiteSpace(text)
        && text.All(c => !char.IsControl(c) && (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.Format || c is '\u200C' or '\u200D'));

    private static void CheckKey(string key) => Check(Key().IsMatch(key), "key");

    private static void CheckPoint(GeoContract point) =>
        Check(point.Latitude is >= -90 and <= 90 && point.Longitude is >= -180 and <= 180, "point");

    private static void Check(bool condition, string field)
    {
        if (!condition)
        {
            throw new InvalidLocationEventException($"Invalid {field}.");
        }
    }

    [GeneratedRegex(@"\A[A-Z]{2}\z")]
    private static partial Regex CountryCode();

    [GeneratedRegex(@"\A[A-Z0-9][A-Z0-9-]{0,38}[A-Z0-9]\z")]
    private static partial Regex Key();

    [GeneratedRegex(@"\A[A-Z]{2,4}\z")]
    private static partial Regex LineCode();

    [GeneratedRegex(@"\A(?=.{2,5}\z)[A-Z]{1,3}[0-9]{0,2}\z")]
    private static partial Regex StationCode();

    [GeneratedRegex(@"\A#[0-9A-F]{6}\z")]
    private static partial Regex Colour();

    [GeneratedRegex(@"\A[A-Z0-9]{3,12}\z")]
    private static partial Regex PostalCode();
}
