using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using ShweEain.Admin.Application;
using ShweEain.Admin.Domain;
using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.Core.Api.Profile;
using ShweEain.Location.Application;
using ShweEain.Location.Domain;
using ShweEain.Reference.Application;
using ShweEain.Reference.Domain;
using NameRecord = ShweEain.Location.Application.NameRecord;

namespace ShweEain.Core.Api.Admin;

/// <summary>
/// Master data in the admin portal (FR-ADM-02, ADR-0022, API_DESIGN §16): transit lines, stations, areas and amenities.
/// Every administrative role may look; <see cref="Permissions.MasterDataManage"/> may change one record at a time. Each
/// change is in the audit log with the old and new values; saving without a change records nothing.
/// </summary>
internal static class MasterDataEndpoints
{
    public static IEndpointRouteBuilder MapMasterDataEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapAdminGroup("/master-data", "Master data");
        group.MapGet("/location", async (ILocationEditor editor, CancellationToken ct) => TypedResults.Ok(await editor.GetAsync(ct).ConfigureAwait(false)))
            .RequirePermission(Permissions.MasterDataView).WithName("GetMasterDataLocation");
        group.MapGet("/amenities", async (IAmenityEditor editor, CancellationToken ct) => TypedResults.Ok(await editor.GetAsync(ct).ConfigureAwait(false)))
            .RequirePermission(Permissions.MasterDataView).WithName("GetMasterDataAmenities");

        var write = group.MapGroup(string.Empty).RequirePermission(Permissions.MasterDataManage).WithMetadata(new RequestSizeLimitAttribute(AdminEndpoints.MaxBodyBytes));
        write.MapPost("/stations", CreateStationAsync).WithName("CreateStation");
        write.MapPost("/stations/{id:int}", UpdateStationAsync).WithName("UpdateStation");
        write.MapPost("/lines", CreateLineAsync).WithName("CreateTransitLine");
        write.MapPost("/lines/{id:int}", UpdateLineAsync).WithName("UpdateTransitLine");
        write.MapPost("/areas", CreateAreaAsync).WithName("CreateArea");
        write.MapPost("/areas/{id:int}", UpdateAreaAsync).WithName("UpdateArea");
        write.MapPost("/amenities", CreateAmenityAsync).WithName("CreateAmenity");
        write.MapPost("/amenities/{id:int}", UpdateAmenityAsync).WithName("UpdateAmenity");
        return app;
    }

    private static Task<IResult> CreateStationAsync(StationRequest body, ILocationEditor editor, ICurrentUser user, HttpContext http, AdminService admin, CancellationToken ct) =>
        StationAsync(body, AuditActions.StationCreated, (actor, edit) => editor.CreateStationAsync(actor, body.Key ?? string.Empty, edit, ct), user, http, admin, ct);

    private static Task<IResult> UpdateStationAsync(int id, StationRequest body, ILocationEditor editor, ICurrentUser user, HttpContext http, AdminService admin, CancellationToken ct) =>
        body.Revision is not { } revision ? MissingRevision()
            : StationAsync(body, AuditActions.StationChanged, (actor, edit) => editor.UpdateStationAsync(actor, id, revision, edit, ct), user, http, admin, ct);

    private static Task<IResult> StationAsync(
        StationRequest body, string action, Func<Guid, StationEdit, Task<LocationChange>> save, ICurrentUser user, HttpContext http, AdminService admin, CancellationToken ct)
    {
        // A missing number or date is an error, never 0 or 0001-01-01.
        if (body is not { Latitude: { } latitude, Longitude: { } longitude })
        {
            return Task.FromResult<IResult>(AdminEndpoints.Invalid("latitude", "latitude and longitude are required."));
        }

        if (body.OpenedOn is not { } openedOn)
        {
            return Task.FromResult<IResult>(AdminEndpoints.Invalid("openedOn", "openedOn is required."));
        }

        if (body.Lines is null || body.Lines.Any(l => l is not { LineCode: not null, StationCode: not null, Sequence: not null }))
        {
            return Task.FromResult<IResult>(AdminEndpoints.Invalid("lines", "Each line needs lineCode, stationCode and sequence."));
        }

        var edit = new StationEdit(Name(body.NameEn, body.NameMy), latitude, longitude, openedOn, body.ClosedOn,
            [.. body.Lines.Select(l => new StationLineRecord(l!.LineCode!, l.StationCode!, l.Sequence!.Value))]);
        return LocationAsync("station", action, actor => save(actor, edit), user, http, admin, ct);
    }

    private static Task<IResult> CreateLineAsync(TransitLineRequest body, ILocationEditor editor, ICurrentUser user, HttpContext http, AdminService admin, CancellationToken ct) =>
        LocationAsync("transit_line", AuditActions.LineCreated, actor => editor.CreateLineAsync(actor, body.Code ?? string.Empty, LineEdit(body), ct), user, http, admin, ct);

    private static Task<IResult> UpdateLineAsync(int id, TransitLineRequest body, ILocationEditor editor, ICurrentUser user, HttpContext http, AdminService admin, CancellationToken ct) =>
        body.Revision is not { } revision ? MissingRevision()
            : LocationAsync("transit_line", AuditActions.LineChanged, actor => editor.UpdateLineAsync(actor, id, revision, LineEdit(body), ct), user, http, admin, ct);

    private static TransitLineEdit LineEdit(TransitLineRequest body) =>
        new(body.TransportType ?? string.Empty, body.Colour ?? string.Empty, Name(body.NameEn, body.NameMy), body.SortOrder ?? -1);

    private static Task<IResult> CreateAreaAsync(AreaRequest body, ILocationEditor editor, ICurrentUser user, HttpContext http, AdminService admin, CancellationToken ct) =>
        LocationAsync("area", AuditActions.AreaCreated,
            actor => editor.CreateAreaAsync(actor, body.Key ?? string.Empty, body.Type ?? string.Empty, new AreaEdit(Name(body.NameEn, body.NameMy), body.ParentKey), ct), user, http, admin, ct);

    private static Task<IResult> UpdateAreaAsync(int id, AreaRequest body, ILocationEditor editor, ICurrentUser user, HttpContext http, AdminService admin, CancellationToken ct) =>
        body.Revision is not { } revision ? MissingRevision()
            : LocationAsync("area", AuditActions.AreaChanged, actor => editor.UpdateAreaAsync(actor, id, revision, new AreaEdit(Name(body.NameEn, body.NameMy), body.ParentKey), ct), user, http, admin, ct);

    private static Task<IResult> CreateAmenityAsync(AmenityRequest body, IAmenityEditor editor, ICurrentUser user, HttpContext http, AdminService admin, CancellationToken ct) =>
        AmenityAsync(body, AuditActions.AmenityCreated, (actor, edit) => editor.CreateAsync(actor, body.Key ?? string.Empty, edit, ct), user, http, admin, ct);

    private static Task<IResult> UpdateAmenityAsync(int id, AmenityRequest body, IAmenityEditor editor, ICurrentUser user, HttpContext http, AdminService admin, CancellationToken ct) =>
        body.Revision is not { } revision ? MissingRevision()
            : AmenityAsync(body, AuditActions.AmenityChanged, (actor, edit) => editor.UpdateAsync(actor, id, revision, edit, ct), user, http, admin, ct);

    private static Task<IResult> AmenityAsync(
        AmenityRequest body, string action, Func<Guid, AmenityEdit, Task<AmenityChange>> save, ICurrentUser user, HttpContext http, AdminService admin, CancellationToken ct)
    {
        if (body.IsActive is not { } isActive)
        {
            return Task.FromResult<IResult>(AdminEndpoints.Invalid("isActive", "isActive is required."));
        }

        var edit = new AmenityEdit(body.CategoryKey ?? string.Empty, new ReferenceNameDto(body.NameEn ?? string.Empty, body.NameMy), isActive, body.SortOrder ?? -1);
        return SaveAsync("amenity", action, async actor =>
        {
            var change = await save(actor, edit).ConfigureAwait(false);
            return new MasterDataChangeResponse(change.Id, change.Key, change.Summary);
        }, user, http, admin, ct);
    }

    private static Task<IResult> LocationAsync(string kind, string action, Func<Guid, Task<LocationChange>> save, ICurrentUser user, HttpContext http, AdminService admin, CancellationToken ct) =>
        SaveAsync(kind, action, async actor =>
        {
            var change = await save(actor).ConfigureAwait(false);
            return new MasterDataChangeResponse(change.Id, change.Key, change.Summary);
        }, user, http, admin, ct);

    private static Task<IResult> SaveAsync(
        string kind, string action, Func<Guid, Task<MasterDataChangeResponse>> save, ICurrentUser user, HttpContext http, AdminService admin, CancellationToken ct) =>
        AdminEndpoints.HandleAsync(async () =>
        {
            var actor = AdminEndpoints.Actor(user, http);
            try
            {
                var change = await save(actor.Id).ConfigureAwait(false);
                if (change.Summary is { } summary)
                {
                    var details = summary.Length <= AuditEntry.MaxDetailsLength ? summary : summary[..(AuditEntry.MaxDetailsLength - 1)] + "…";
                    await admin.AuditAsync(new AuditRecord(actor.Id, actor.Roles, action, kind, change.Key, Details: details, CorrelationId: actor.CorrelationId), ct).ConfigureAwait(false);
                }

                return TypedResults.Ok(change);
            }
            catch (LocationDomainException ex)
            {
                return Problem(ex.Code, ex.Message);
            }
            catch (ReferenceDomainException ex)
            {
                return Problem(ex.Code, ex.Message);
            }
        });

    private static Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult Problem(string code, string message) => ProfileEndpoints.Problem(code switch
    {
        "location.not_found" or "reference.not_found" => StatusCodes.Status404NotFound,
        "location.changed" or "reference.changed" or "location.key_taken" or "reference.key_taken" => StatusCodes.Status409Conflict,
        _ => StatusCodes.Status422UnprocessableEntity,
    }, code, message);

    private static Task<IResult> MissingRevision() => Task.FromResult<IResult>(AdminEndpoints.Invalid("revision", "revision is required."));

    private static NameRecord Name(string? en, string? my) => new(en ?? string.Empty, my);
}

// Request bodies refuse unknown fields (400). Keys and codes count only when creating; updates need the revision read before.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record StationLineRequest(string? LineCode, string? StationCode, int? Sequence);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record StationRequest(
    string? Key, long? Revision, string? NameEn, string? NameMy, double? Latitude, double? Longitude, DateOnly? OpenedOn, DateOnly? ClosedOn, IReadOnlyList<StationLineRequest?>? Lines);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record TransitLineRequest(string? Code, long? Revision, string? TransportType, string? Colour, string? NameEn, string? NameMy, int? SortOrder);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record AreaRequest(string? Key, long? Revision, string? Type, string? NameEn, string? NameMy, string? ParentKey);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record AmenityRequest(string? Key, long? Revision, string? CategoryKey, string? NameEn, string? NameMy, bool? IsActive, int? SortOrder);

/// <summary><c>Summary</c> is null when the saved values were already the current ones.</summary>
internal sealed record MasterDataChangeResponse(int Id, string Key, string? Summary);
