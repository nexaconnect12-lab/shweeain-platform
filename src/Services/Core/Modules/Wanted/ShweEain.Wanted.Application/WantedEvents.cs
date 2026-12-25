using System.Text.Json;
using ShweEain.Wanted.Domain;

namespace ShweEain.Wanted.Application;

/// <summary>An integration event row for <c>wanted.outbox</c> (ADR-0005, ADR-0016).</summary>
public sealed record WantedOutboxMessage(
    Guid Id,
    string EventType,
    int EventVersion,
    Guid AggregateId,
    long AggregateVersion,
    string Priority,
    string Payload,
    DateTimeOffset OccurredAt);

/// <summary>
/// Integration events of the Wanted module (exchange <c>wanted.events</c>, ADR-0016). Every saved change of an ad writes
/// one event with the ad's version: <c>wanted.request_published</c> while the ad is an active demand request (with its
/// criteria as a SearchFilter v1, so the Search service matches it with the search rules), otherwise
/// <c>wanted.request_withdrawn</c>. Each is a snapshot: a lost or repeated event is harmless.
/// </summary>
public static class WantedEvents
{
    public const string Published = "wanted.request_published";
    public const string Withdrawn = "wanted.request_withdrawn";
    public const string NormalPriority = "normal";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>The event for the ad's current state; <paramref name="removed"/> when the row is being deleted.</summary>
    public static WantedOutboxMessage For(WantedAd ad, bool removed)
    {
        ArgumentNullException.ThrowIfNull(ad);
        var version = removed ? ad.Version + 1 : ad.Version;
        var occurredAt = ad.UpdatedAt;
        if (!removed && ad.State == WantedState.Active && ad.DeletedAt is null && WantedAd.IsDemand(ad.Kind)
            && ad.Criteria is { } criteria && ad.PublishedAt is { } published && ad.ExpiresAt is { } expires)
        {
            return Envelope(Published, ad.Id, version, ad.CountryCode, occurredAt, new
            {
                RequestId = ad.Id,
                ad.OwnerId,
                ad.CountryCode,
                PublishedAt = ad.FreshAt ?? published,
                ExpiresAt = expires,
                Filter = Filter(criteria, ad.CountryCode),
            });
        }

        return Envelope(Withdrawn, ad.Id, version, ad.CountryCode, occurredAt, new { RequestId = ad.Id });
    }

    /// <summary>
    /// SEARCH_FILTER_SPECIFICATION.md v1. The rules Phase 15 matched with: stations or lines within the distance (unset:
    /// the search default) or an area, price on the budget's basis up to its maximum, deposit within the limit, room types,
    /// arrangements, property types and cooking, places for a group of 2 or more, sharing, availability by the move-in
    /// date plus flexible days, and the lease length. Preferred amenities are left out: they never exclude a room.
    /// </summary>
    internal static object Filter(WantedCriteria c, string countryCode) => new
    {
        FilterVersion = 1,
        Country = countryCode,
        Location = c.HasLocation
            ? new
            {
                Stations = c.StationIds.Count > 0 ? c.StationIds : null,
                Lines = c.LineCodes.Count > 0 ? c.LineCodes : null,
                c.MaxDistanceM,
                Areas = c.AreaIds.Count > 0 ? c.AreaIds : null,
            }
            : null,
        Price = new { Basis = Wire.Of(c.Budget.Basis), Max = c.Budget.Max },
        c.MaxDeposit,
        RoomTypes = Values(c.RoomTypes),
        Arrangements = Values(c.Arrangements),
        PropertyTypes = Values(c.PropertyTypes),
        Cooking = Values(c.Cooking),
        GroupSize = c.GroupSize >= 2 ? c.GroupSize : (int?)null,
        c.MaxSharing,
        Availability = new { MoveIn = c.MoveIn, FlexibleDays = c.FlexibleDays > 0 ? c.FlexibleDays : (int?)null, c.LeaseMonths },
    };

    private static string[]? Values<TEnum>(IReadOnlyList<TEnum> values)
        where TEnum : struct, Enum => values.Count > 0 ? [.. values.Select(Wire.Of)] : null;

    private static WantedOutboxMessage Envelope(string type, Guid id, long version, string countryCode, DateTimeOffset occurredAt, object data)
    {
        var eventId = Guid.CreateVersion7(occurredAt);
        var payload = JsonSerializer.Serialize(new
        {
            EventId = eventId,
            EventType = type,
            EventVersion = 1,
            OccurredAt = occurredAt,
            AggregateId = id,
            AggregateVersion = version,
            CorrelationId = (string?)null,
            Priority = NormalPriority,
            Data = data,
        }, Json);
        return new WantedOutboxMessage(eventId, type, 1, id, version, NormalPriority, payload, occurredAt);
    }
}
