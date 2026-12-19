using System.Text.Json;
using ShweEain.Profile.Domain;

namespace ShweEain.Profile.Application;

/// <summary>
/// Integration events of the Profile module (exchange <c>profile.events</c>, DOMAIN_EVENTS.md "as built" Phases 11–12).
/// All carry the user's event version (<see cref="Domain.UserProfile.BlocksVersion"/>, one counter per user for every
/// profile event), so a replica applies each kind of event in order (it keeps the last version per kind) and the
/// deletion, with the highest version, can never be overtaken.
/// </summary>
public static class ProfileEvents
{
    /// <summary>The user's complete block list after a change (a snapshot, not a delta: a lost or reordered event is harmless).</summary>
    public const string BlocksChanged = "profile.blocks_changed";

    /// <summary>The account was deleted. Version = last block-list version + 1. Replicas delete everything about the user.</summary>
    public const string AccountDeleted = "profile.account_deleted";

    /// <summary>The advertiser's type or "contact verified" state changed (Phase 12). A snapshot of both.</summary>
    public const string AdvertiserChanged = "profile.advertiser_changed";

    public const string NormalPriority = "normal";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public sealed record BlocksChangedData(Guid UserId, IReadOnlyList<Guid> BlockedUserIds);

    public sealed record AccountDeletedData(Guid UserId);

    public sealed record AdvertiserChangedData(Guid UserId, string AdvertiserType, bool ContactVerified);

    public static OutboxMessage ForBlocks(Guid userId, long version, IEnumerable<UserBlock> blocks, DateTimeOffset now, string? correlationId)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        var blocked = blocks.Select(b => b.BlockedUserId).Distinct().Order().ToList();
        return Envelope(BlocksChanged, userId, version, now, correlationId, new BlocksChangedData(userId, blocked));
    }

    public static OutboxMessage ForAdvertiser(Guid userId, long version, AdvertiserKind kind, bool contactVerified, DateTimeOffset now, string? correlationId) =>
        Envelope(AdvertiserChanged, userId, version, now, correlationId, new AdvertiserChangedData(userId, EnumTexts.Advertiser(kind), contactVerified));

    public static OutboxMessage ForDeletion(Guid userId, long version, DateTimeOffset now, string? correlationId) =>
        Envelope(AccountDeleted, userId, version, now, correlationId, new AccountDeletedData(userId));

    private static class EnumTexts
    {
        public static string Advertiser(AdvertiserKind kind) => kind switch
        {
            AdvertiserKind.Owner => "owner",
            AdvertiserKind.AuthorisedTenant => "authorised_tenant",
            AdvertiserKind.Agent => "agent",
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
    }

    private static OutboxMessage Envelope(string type, Guid userId, long version, DateTimeOffset occurredAt, string? correlationId, object data)
    {
        var id = Guid.CreateVersion7(occurredAt);
        var payload = JsonSerializer.Serialize(new
        {
            EventId = id,
            EventType = type,
            EventVersion = 1,
            OccurredAt = occurredAt,
            AggregateId = userId,
            AggregateVersion = version,
            CorrelationId = correlationId,
            Priority = NormalPriority,
            Data = data,
        }, Json);
        return new OutboxMessage(id, type, 1, userId, version, NormalPriority, payload, occurredAt);
    }
}
