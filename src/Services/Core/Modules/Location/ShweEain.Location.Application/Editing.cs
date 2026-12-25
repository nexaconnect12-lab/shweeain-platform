namespace ShweEain.Location.Application;

// Single corrections made by staff in the admin portal (ADR-0022). Bulk data still comes from dataset files.

public sealed record StationEdit(NameRecord Name, double Latitude, double Longitude, DateOnly OpenedOn, DateOnly? ClosedOn, IReadOnlyList<StationLineRecord> Lines);

/// <summary><c>TransportType</c> is <c>mrt</c> or <c>lrt</c>.</summary>
public sealed record TransitLineEdit(string TransportType, string Colour, NameRecord Name, int SortOrder);

/// <summary>The type of an area is fixed once it exists.</summary>
public sealed record AreaEdit(NameRecord Name, string? ParentKey);

public sealed record EditableStation(
    int Id, string Key, NameDto Name, double Latitude, double Longitude, DateOnly OpenedOn, DateOnly? ClosedOn,
    IReadOnlyList<StationLineRecord> Lines, DateTimeOffset? EditedAt, long Revision);

public sealed record EditableTransitLine(int Id, string Code, string TransportType, string Colour, NameDto Name, int SortOrder, DateTimeOffset? EditedAt, long Revision);

public sealed record EditableArea(int Id, string Key, string Type, NameDto Name, string? ParentKey, DateTimeOffset? EditedAt, long Revision);

/// <summary>Everything the portal can edit for the default country.</summary>
public sealed record EditableLocationData(IReadOnlyList<EditableTransitLine> Lines, IReadOnlyList<EditableStation> Stations, IReadOnlyList<EditableArea> Areas);

/// <summary>What an edit did. <c>Summary</c> lists each changed value (for the audit log) and is null when nothing changed.</summary>
public sealed record LocationChange(int Id, string Key, string? Summary);

/// <summary>
/// Changes one record of the default country, with its search event, in one transaction. Nothing can be deleted:
/// a station leaves service with a closing date. Updates name the revision they are based on.
/// </summary>
/// <remarks>Failures are <c>LocationDomainException</c>: <c>location.not_found</c>, <c>location.changed</c> (someone else was faster) or a rule.</remarks>
public interface ILocationEditor
{
    Task<EditableLocationData> GetAsync(CancellationToken cancellationToken);

    Task<LocationChange> CreateStationAsync(Guid editorId, string key, StationEdit edit, CancellationToken cancellationToken);

    Task<LocationChange> UpdateStationAsync(Guid editorId, int id, long revision, StationEdit edit, CancellationToken cancellationToken);

    Task<LocationChange> CreateLineAsync(Guid editorId, string code, TransitLineEdit edit, CancellationToken cancellationToken);

    Task<LocationChange> UpdateLineAsync(Guid editorId, int id, long revision, TransitLineEdit edit, CancellationToken cancellationToken);

    Task<LocationChange> CreateAreaAsync(Guid editorId, string key, string type, AreaEdit edit, CancellationToken cancellationToken);

    Task<LocationChange> UpdateAreaAsync(Guid editorId, int id, long revision, AreaEdit edit, CancellationToken cancellationToken);
}
