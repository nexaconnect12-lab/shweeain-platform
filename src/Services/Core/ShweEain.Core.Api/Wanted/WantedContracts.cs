using System.Globalization;
using ShweEain.Wanted.Application;
using ShweEain.Wanted.Domain;

namespace ShweEain.Core.Api.Wanted;

// Wire shapes of the Wanted API (API_DESIGN.md §6.5). Enum values are snake_case text; dates are yyyy-MM-dd.

internal sealed record BudgetBody(decimal? Max, string? Basis);

internal sealed record CriteriaBody(
    IReadOnlyList<int>? StationIds,
    IReadOnlyList<string>? LineCodes,
    int? MaxDistanceM,
    BudgetBody? Budget,
    decimal? MaxDeposit,
    IReadOnlyList<string>? RoomTypes,
    IReadOnlyList<string>? Arrangements,
    IReadOnlyList<string>? PropertyTypes,
    IReadOnlyList<string>? Cooking,
    int? GroupSize,
    int? MaxSharing,
    string? MoveIn,
    int? FlexibleDays,
    int? LeaseMonths,
    IReadOnlyList<int>? PreferredAmenityIds,
    IReadOnlyList<int>? AreaIds);

internal sealed record LifestyleBody(IReadOnlyList<string>? AboutMe, IReadOnlyList<string>? LookingFor);

internal sealed record TextBody(string? My, string? En);

/// <summary>A new ad (<c>POST</c>) or a change (<c>PUT</c>, with <see cref="Version"/>).</summary>
internal sealed record WantedBody(
    long? Version,
    string? Kind,
    CriteriaBody? Criteria,
    Guid? LinkedListingId,
    LifestyleBody? Lifestyle,
    TextBody? Description,
    IReadOnlyList<string>? ContactChannels)
{
    private const int MaxListItems = 20;

    /// <summary>Checks the shape (values are checked by the domain); null with <paramref name="errors"/> filled when it is wrong.</summary>
    public WantedRequest? ToRequest(Dictionary<string, string[]> errors)
    {
        if (!Wire.TryParse<WantedKind>(Kind, out var kind))
        {
            errors["kind"] = [$"One of: {string.Join(", ", Enum.GetValues<WantedKind>().Select(Wire.Of))}."];
        }

        CriteriaInput? criteria = null;
        if (Criteria is { } c)
        {
            criteria = ToCriteria(c, errors);
        }

        foreach (var (field, count) in new[]
        {
            ("criteria.stationIds", Criteria?.StationIds?.Count ?? 0), ("criteria.lineCodes", Criteria?.LineCodes?.Count ?? 0),
            ("criteria.areaIds", Criteria?.AreaIds?.Count ?? 0), ("criteria.preferredAmenityIds", Criteria?.PreferredAmenityIds?.Count ?? 0), ("lifestyle.aboutMe", Lifestyle?.AboutMe?.Count ?? 0), ("lifestyle.lookingFor", Lifestyle?.LookingFor?.Count ?? 0),
            ("contactChannels", ContactChannels?.Count ?? 0),
        })
        {
            if (count > MaxListItems)
            {
                errors[field] = [$"At most {MaxListItems} items."];
            }
        }

        var channels = WantedEndpoints.ParseList<ContactChannel>(ContactChannels, "contactChannels", errors);
        if (errors.Count > 0)
        {
            return null;
        }

        return new WantedRequest(
            kind, criteria, LinkedListingId, Lifestyle?.AboutMe, Lifestyle?.LookingFor, Description?.My, Description?.En, channels);
    }

    private static CriteriaInput? ToCriteria(CriteriaBody c, Dictionary<string, string[]> errors)
    {
        if (c.Budget?.Max is not { } max)
        {
            errors["criteria.budget.max"] = ["The most you can pay."];
        }

        if (!Wire.TryParse<PriceBasis>(c.Budget?.Basis, out var basis))
        {
            errors["criteria.budget.basis"] = [$"One of: {string.Join(", ", Enum.GetValues<PriceBasis>().Select(Wire.Of))}."];
        }

        if (!DateOnly.TryParseExact(c.MoveIn, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var moveIn))
        {
            errors["criteria.moveIn"] = ["A date as yyyy-MM-dd."];
        }

        var roomTypes = WantedEndpoints.ParseList<RoomType>(c.RoomTypes, "criteria.roomTypes", errors);
        var arrangements = WantedEndpoints.ParseList<Arrangement>(c.Arrangements, "criteria.arrangements", errors);
        var propertyTypes = WantedEndpoints.ParseList<PropertyType>(c.PropertyTypes, "criteria.propertyTypes", errors);
        var cooking = WantedEndpoints.ParseList<Cooking>(c.Cooking, "criteria.cooking", errors);
        if (errors.Count > 0)
        {
            return null;
        }

        return new CriteriaInput(
            c.StationIds, c.LineCodes, c.MaxDistanceM, c.Budget!.Max!.Value, basis, c.MaxDeposit, roomTypes, arrangements, propertyTypes, cooking,
            c.GroupSize ?? 1, c.MaxSharing, moveIn, c.FlexibleDays ?? 0, c.LeaseMonths, c.PreferredAmenityIds, c.AreaIds);
    }
}

internal sealed record RepostBody(string? MoveIn);

internal sealed record NameResponse(string En, string? My);

/// <summary>A lifestyle item; retired ones (<c>active: false</c>) are listed for ads that still carry them, not offered.</summary>
internal sealed record LifestyleOptionResponse(string Key, NameResponse Name, bool Active);

internal sealed record LifestyleListResponse(IReadOnlyList<LifestyleOptionResponse> Items);

internal sealed record StationResponse(int Id, NameResponse Name, IReadOnlyList<string> Lines);

internal sealed record AreaResponse(int Id, NameResponse Name);

internal sealed record BudgetResponse(decimal Max, string Currency, string Basis);

internal sealed record CriteriaResponse(
    IReadOnlyList<StationResponse> Stations,
    IReadOnlyList<string> LineCodes,
    int? MaxDistanceM,
    BudgetResponse Budget,
    decimal? MaxDeposit,
    IReadOnlyList<string> RoomTypes,
    IReadOnlyList<string> Arrangements,
    IReadOnlyList<string> PropertyTypes,
    IReadOnlyList<string> Cooking,
    int GroupSize,
    int? MaxSharing,
    string MoveIn,
    int FlexibleDays,
    int? LeaseMonths,
    IReadOnlyList<int> PreferredAmenityIds,
    IReadOnlyList<AreaResponse> Areas)
{
    public static CriteriaResponse From(CriteriaView view)
    {
        var c = view.Criteria;
        return new CriteriaResponse(
            [.. view.Stations.Select(s => new StationResponse(s.StationId, new NameResponse(s.NameEn, s.NameMy), s.LineCodes))],
            c.LineCodes,
            c.MaxDistanceM,
            new BudgetResponse(c.Budget.Max, c.Budget.Currency, Wire.Of(c.Budget.Basis)),
            c.MaxDeposit,
            [.. c.RoomTypes.Select(Wire.Of)],
            [.. c.Arrangements.Select(Wire.Of)],
            [.. c.PropertyTypes.Select(Wire.Of)],
            [.. c.Cooking.Select(Wire.Of)],
            c.GroupSize,
            c.MaxSharing,
            c.MoveIn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            c.FlexibleDays,
            c.LeaseMonths,
            c.PreferredAmenityIds,
            [.. view.Areas.Select(a => new AreaResponse(a.AreaId, new NameResponse(a.NameEn, a.NameMy)))]);
    }
}

internal sealed record LifestyleResponse(IReadOnlyList<string> AboutMe, IReadOnlyList<string> LookingFor);

internal sealed record TextResponse(string? My, string? En);

/// <summary>An ad as other signed-in users see it: no owner ID, name or contact value.</summary>
internal sealed record WantedResponse(
    Guid Id,
    string Kind,
    CriteriaResponse? Criteria,
    Guid? LinkedListingId,
    LifestyleResponse Lifestyle,
    TextResponse Description,
    IReadOnlyList<string> ContactChannels,
    DateTimeOffset? PostedAt,
    bool Mine)
{
    public static WantedResponse From(WantedView v) => new(
        v.Id,
        Wire.Of(v.Kind),
        v.Criteria is null ? null : CriteriaResponse.From(v.Criteria),
        v.LinkedListingId,
        new LifestyleResponse(v.Lifestyle.AboutMe, v.Lifestyle.LookingFor),
        new TextResponse(v.DescriptionMy, v.DescriptionEn),
        [.. v.ContactChannels.Select(Wire.Of)],
        v.FreshAt,
        v.Mine);
}

internal sealed record WantedModerationResponse(Guid OwnerId, MyWantedResponse Request);

internal sealed record MyWantedResponse(
    WantedResponse Ad,
    string State,
    long Version,
    IReadOnlyList<string> ReviewReasons,
    IReadOnlyList<string> Commands,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? PublishedAt,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset? RepostAvailableAt,
    int RepostCount,
    DateTimeOffset? RemovedAt)
{
    public static MyWantedResponse From(MyWantedView v) => new(
        WantedResponse.From(v.Ad),
        Wire.Of(v.State),
        v.Version,
        [.. v.ReviewReasons.Order().Select(Wire.Of)],
        [.. v.Commands.Select(Wire.Of)],
        v.CreatedAt,
        v.UpdatedAt,
        v.PublishedAt,
        v.ExpiresAt,
        v.RepostAvailableAt,
        v.RepostCount,
        v.RemovedAt);
}

internal sealed record WantedPageResponse(IReadOnlyList<WantedResponse> Items, string? NextCursor);

internal sealed record WantedListResponse(IReadOnlyList<WantedResponse> Items);

internal sealed record MyWantedListResponse(IReadOnlyList<MyWantedResponse> Items);

/// <summary>The review queue; <c>BulkLimit</c>: how many of them can be rejected together (ADR-0026).</summary>
internal sealed record FoundWantedResponse(IReadOnlyList<WantedModerationResponse> Items, Guid? NextCursor);

internal sealed record WantedModerationListResponse(IReadOnlyList<MyWantedResponse> Items, int BulkLimit);

internal sealed record WantedEditedResponse(MyWantedResponse Ad, bool HeldForReview);
