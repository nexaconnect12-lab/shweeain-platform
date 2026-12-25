using System.Text.RegularExpressions;

namespace ShweEain.Location.Domain;

public enum TransportType
{
    Mrt = 0,
    Lrt = 1,
}

/// <summary>A transit line such as <c>NSL</c> (MRT_SEARCH_DESIGN.md §1).</summary>
public sealed partial class TransitLine : IPortalEditable
{
    private TransitLine()
    {
        CountryCode = string.Empty;
        Code = string.Empty;
        Colour = string.Empty;
        Name = null!;
    }

    public int Id { get; private set; }

    public string CountryCode { get; private set; }

    public string Code { get; private set; }

    public TransportType TransportType { get; private set; }

    /// <summary>Official line colour as <c>#RRGGBB</c>.</summary>
    public string Colour { get; private set; }

    public LocalizedName Name { get; private set; }

    public int SortOrder { get; private set; }

    /// <summary>When staff last changed this record in the admin portal; <c>null</c> while it is as imported (ADR-0022).</summary>
    public DateTimeOffset? EditedAt { get; private set; }

    public void MarkEdited(DateTimeOffset at) => EditedAt = at;

    public void ClearEdited() => EditedAt = null;

    public static TransitLine Create(string countryCode, string code, TransportType transportType, string colour, LocalizedName name, int sortOrder)
    {
        var line = new TransitLine { CountryCode = LocationCodes.CountryCode(countryCode), Code = LocationCodes.LineCode(code) };
        line.Update(transportType, colour, name, sortOrder);
        return line;
    }

    /// <summary>Applies new values. Returns <c>true</c> if anything changed.</summary>
    public bool Update(TransportType transportType, string colour, LocalizedName name, int sortOrder)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!Enum.IsDefined(transportType))
        {
            throw new LocationDomainException("location.transport_type_invalid", "Unknown transport type.");
        }

        var normalizedColour = colour?.Trim().ToUpperInvariant();
        if (normalizedColour is null || !ColourPattern().IsMatch(normalizedColour))
        {
            throw new LocationDomainException("location.line_colour_invalid", "Line colours are #RRGGBB.");
        }

        if (sortOrder < 0)
        {
            throw new LocationDomainException("location.sort_order_invalid", "Sort order cannot be negative.");
        }

        var changed = TransportType != transportType || Colour != normalizedColour || !Equals(Name, name) || SortOrder != sortOrder;
        TransportType = transportType;
        Colour = normalizedColour;
        Name = name;
        SortOrder = sortOrder;
        return changed;
    }

    [GeneratedRegex(@"\A#[0-9A-F]{6}\z", RegexOptions.CultureInvariant)]
    private static partial Regex ColourPattern();
}

/// <summary>Membership of a station in a line, with the station's code on that line (for example <c>NS24</c>).</summary>
public sealed class StationLine
{
    private StationLine()
    {
        StationCode = string.Empty;
        Line = null!;
    }

    internal StationLine(TransitLine line, string stationCode, int sequence)
    {
        Line = line;
        LineId = line.Id;
        StationCode = stationCode;
        Sequence = sequence;
    }

    public int StationId { get; private set; }

    public int LineId { get; private set; }

    /// <summary>Loaded with the station (the importer and queries include it).</summary>
    public TransitLine Line { get; private set; }

    public string StationCode { get; private set; }

    /// <summary>Position along the line, starting at 1.</summary>
    public int Sequence { get; private set; }

    internal void Change(string stationCode, int sequence)
    {
        StationCode = stationCode;
        Sequence = sequence;
    }
}

/// <summary>A requested line membership, used to create or update a station.</summary>
public sealed record StationLineSpec(TransitLine Line, string StationCode, int Sequence);

/// <summary>
/// One physical station. An interchange is one station with several <see cref="StationLine"/> rows
/// (MRT_SEARCH_DESIGN.md §1). Future stations have a future <see cref="OpenedOn"/>; closed stations a
/// <see cref="ClosedOn"/>. Neither is selectable nor used for distances on dates when it is not open.
/// </summary>
public sealed class TransitStation : IPortalEditable
{
    /// <summary>The search service accepts at most this many lines per station.</summary>
    public const int MaxLines = 10;

    private readonly List<StationLine> _lines = [];

    private TransitStation()
    {
        Key = string.Empty;
        CountryCode = string.Empty;
        Name = null!;
    }

    public int Id { get; private set; }

    /// <summary>Stable key from the dataset, for example <c>SYN-STN-001</c>.</summary>
    public string Key { get; private set; }

    public string CountryCode { get; private set; }

    public LocalizedName Name { get; private set; }

    public GeoPoint Location { get; private set; }

    public DateOnly OpenedOn { get; private set; }

    /// <summary>First day the station is no longer in service; <c>null</c> while it is in service.</summary>
    public DateOnly? ClosedOn { get; private set; }

    /// <summary>When staff last changed this record in the admin portal; <c>null</c> while it is as imported (ADR-0022).</summary>
    public DateTimeOffset? EditedAt { get; private set; }

    public void MarkEdited(DateTimeOffset at) => EditedAt = at;

    public void ClearEdited() => EditedAt = null;

    public IReadOnlyCollection<StationLine> Lines => _lines;

    public bool IsInterchange => _lines.Count > 1;

    public static TransitStation Create(
        string key,
        string countryCode,
        LocalizedName name,
        GeoPoint location,
        DateOnly openedOn,
        DateOnly? closedOn,
        IEnumerable<StationLineSpec> lines)
    {
        var station = new TransitStation { Key = LocationCodes.ExternalKey(key), CountryCode = LocationCodes.CountryCode(countryCode) };
        station.Update(name, location, openedOn, closedOn, lines);
        return station;
    }

    /// <summary>Applies new values and line memberships. Returns <c>true</c> if anything changed.</summary>
    public bool Update(LocalizedName name, GeoPoint location, DateOnly openedOn, DateOnly? closedOn, IEnumerable<StationLineSpec> lines)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(lines);

        if (closedOn is { } closed && closed <= openedOn)
        {
            throw new LocationDomainException("location.station_dates_invalid", "A station must close after it opens.");
        }

        var requested = lines.Select(Validate).ToList();
        if (requested.Count == 0)
        {
            throw new LocationDomainException("location.station_lines_required", "A station must be on at least one line.");
        }

        if (requested.Count > MaxLines)
        {
            throw new LocationDomainException("location.station_lines_too_many", $"A station can be on at most {MaxLines} lines.");
        }

        if (requested.Select(l => l.Line.Code).Distinct().Count() != requested.Count)
        {
            throw new LocationDomainException("location.station_line_duplicate", "A station can be on each line only once.");
        }

        var current = _lines.Select(l => (l.Line.Code, l.StationCode, l.Sequence)).OrderBy(x => x.Code, StringComparer.Ordinal);
        var next = requested.Select(l => (l.Line.Code, l.StationCode, l.Sequence)).OrderBy(x => x.Code, StringComparer.Ordinal);
        var linesChanged = !current.SequenceEqual(next);

        var changed = linesChanged || !Equals(Name, name) || Location != location || OpenedOn != openedOn || ClosedOn != closedOn;

        Name = name;
        Location = location;
        OpenedOn = openedOn;
        ClosedOn = closedOn;
        if (linesChanged)
        {
            // Reconcile in place so an unchanged membership keeps its identity (station, line).
            _lines.RemoveAll(existing => requested.All(r => r.Line.Code != existing.Line.Code));
            foreach (var spec in requested)
            {
                var existing = _lines.Find(l => l.Line.Code == spec.Line.Code);
                if (existing is null)
                {
                    _lines.Add(new StationLine(spec.Line, spec.StationCode, spec.Sequence));
                }
                else
                {
                    existing.Change(spec.StationCode, spec.Sequence);
                }
            }
        }

        return changed;
    }

    /// <summary>Changes only the position on one line (another station was put in front of this one).</summary>
    public void MoveOnLine(string lineCode, int sequence)
    {
        if (sequence < 1 || _lines.Find(l => l.Line.Code == lineCode) is not { } membership)
        {
            throw new LocationDomainException("location.station_sequence_invalid", "Station sequence numbers start at 1.");
        }

        membership.Change(membership.StationCode, sequence);
    }

    /// <summary>In service on <paramref name="date"/>: opened on or before it and not yet closed.</summary>
    public bool IsOpenOn(DateOnly date) => OpenedOn <= date && (ClosedOn is null || date < ClosedOn);

    private StationLineSpec Validate(StationLineSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(spec.Line);
        if (spec.Line.CountryCode != CountryCode)
        {
            throw new LocationDomainException("location.station_line_country", "A station's lines must be in the same country.");
        }

        if (spec.Sequence < 1)
        {
            throw new LocationDomainException("location.station_sequence_invalid", "Station sequence numbers start at 1.");
        }

        return spec with { StationCode = LocationCodes.StationCode(spec.StationCode) };
    }
}
