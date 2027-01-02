using System.Text.Json;
using System.Text.Json.Serialization;

namespace ShweEain.Search.Application;

// Consumer-side contract of the profile events (DOMAIN_EVENTS.md, "as built" Phases 11–12). Search keeps each user's
// block list so it can hide blocked advertisers without calling Profile at query time (R-06, K-40), and each
// advertiser's type and "contact verified" state for the advertiser filters and ranking (K-38). All events of a user
// share one version counter; blocks and advertiser data each keep their own last applied version, so one kind of event
// never hides a delayed event of the other kind. The deletion tombstone stops both.

public sealed record ProfileEventEnvelope(
    Guid EventId,
    string EventType,
    int EventVersion,
    DateTimeOffset OccurredAt,
    Guid AggregateId,
    long AggregateVersion,
    string? CorrelationId,
    string Priority,
    JsonElement Data);

public sealed record BlocksChangedContract(Guid UserId, IReadOnlyList<Guid> BlockedUserIds);

public sealed record AccountDeletedContract(Guid UserId);

/// <summary>
/// <c>VerifiedChannels</c>: the kinds of confirmed contact tenants can see. Null in events written before K-79, whose
/// "contact verified" only meant a confirmed e-mail address, so they earn no badge.
/// </summary>
public sealed record AdvertiserChangedContract(Guid UserId, string AdvertiserType, bool ContactVerified, IReadOnlyList<string>? VerifiedChannels = null);

/// <summary>Writes the block replica; each write applies only if its version is newer than the user's stored one.</summary>
public interface IUserBlockWriter
{
    Task<IndexOutcome> ReplaceBlocksAsync(Guid userId, long version, IReadOnlyCollection<Guid> blockedUserIds, CancellationToken cancellationToken);

    /// <summary>Deletes everything Search keeps about the user and leaves a tombstone, so a late event cannot bring it back.</summary>
    Task<IndexOutcome> DeleteUserAsync(Guid userId, long version, CancellationToken cancellationToken);

    /// <summary>
    /// Stores the advertiser's type and the kinds of confirmed contact tenants can see if <paramref name="version"/> is newer than the last
    /// applied advertiser event, and updates the user's indexed listings: "contact verified" when a listing offers one of them.
    /// </summary>
    Task<IndexOutcome> ApplyAdvertiserAsync(Guid userId, long version, string advertiserType, IReadOnlyCollection<string> verifiedChannels, CancellationToken cancellationToken);
}

public sealed class InvalidProfileEventException : Exception
{
    public InvalidProfileEventException()
    {
    }

    public InvalidProfileEventException(string message)
        : base(message)
    {
    }

    public InvalidProfileEventException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Validates and applies one profile event.</summary>
public sealed class ProfileEventProcessor(IUserBlockWriter writer)
{
    public const string BlocksChanged = "profile.blocks_changed";
    public const string AccountDeleted = "profile.account_deleted";
    public const string AdvertiserChanged = "profile.advertiser_changed";

    /// <summary>Same limit as the largest configurable block list (Profile:MaxBlocks).</summary>
    public const int MaxBlocks = 5000;

    private const int MaxChannels = 10;

    public static readonly IReadOnlySet<string> Events = new HashSet<string>(StringComparer.Ordinal) { BlocksChanged, AccountDeleted, AdvertiserChanged };

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    public async Task<IndexOutcome> HandleAsync(ReadOnlyMemory<byte> body, CancellationToken cancellationToken)
    {
        ProfileEventEnvelope envelope;
        try
        {
            envelope = JsonSerializer.Deserialize<ProfileEventEnvelope>(body.Span, Json) ?? throw new InvalidProfileEventException("Empty message.");
        }
        catch (JsonException ex)
        {
            throw new InvalidProfileEventException("Not a profile event envelope.", ex);
        }

        if (!Events.Contains(envelope.EventType) || envelope.EventVersion != 1)
        {
            return IndexOutcome.Ignored;
        }

        Check(envelope.AggregateId != Guid.Empty, "aggregateId");
        Check(envelope.AggregateVersion > 0, "aggregateVersion");
        if (envelope.EventType == BlocksChanged)
        {
            var data = Data<BlocksChangedContract>(envelope);
            Check(data.UserId == envelope.AggregateId, "userId");
            Check(data.BlockedUserIds.Count <= MaxBlocks, "blockedUserIds");
            Check(data.BlockedUserIds.All(id => id != Guid.Empty && id != data.UserId), "blockedUserIds");
            return await writer.ReplaceBlocksAsync(data.UserId, envelope.AggregateVersion, [.. data.BlockedUserIds.Distinct()], cancellationToken).ConfigureAwait(false);
        }

        if (envelope.EventType == AdvertiserChanged)
        {
            var advertiser = Data<AdvertiserChangedContract>(envelope);
            Check(advertiser.UserId == envelope.AggregateId, "userId");
            Check(SearchValues.AdvertiserTypes.Contains(advertiser.AdvertiserType), "advertiserType");
            Check(advertiser.VerifiedChannels is not { } channels || (channels.Count <= MaxChannels && channels.All(c => c is { Length: > 0 and <= 30 })), "verifiedChannels");
            return await writer.ApplyAdvertiserAsync(advertiser.UserId, envelope.AggregateVersion, advertiser.AdvertiserType, [.. (advertiser.VerifiedChannels ?? []).Distinct().Order()], cancellationToken).ConfigureAwait(false);
        }

        var deleted = Data<AccountDeletedContract>(envelope);
        Check(deleted.UserId == envelope.AggregateId, "userId");
        return await writer.DeleteUserAsync(deleted.UserId, envelope.AggregateVersion, cancellationToken).ConfigureAwait(false);
    }

    private static T Data<T>(ProfileEventEnvelope envelope)
    {
        try
        {
            return envelope.Data.Deserialize<T>(Json) ?? throw new InvalidProfileEventException("Missing data.");
        }
        catch (JsonException ex)
        {
            throw new InvalidProfileEventException("Malformed data of " + envelope.EventType + ".", ex);
        }
    }

    private static void Check(bool condition, string field)
    {
        if (!condition)
        {
            throw new InvalidProfileEventException("Invalid " + field + ".");
        }
    }
}
