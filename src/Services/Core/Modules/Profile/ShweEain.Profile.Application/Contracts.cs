using System.ComponentModel.DataAnnotations;
using ShweEain.Profile.Domain;

namespace ShweEain.Profile.Application;

/// <summary>Profile settings (configuration section <c>Profile</c>).</summary>
public sealed class ProfileOptions
{
    public const string SectionName = "Profile";

    /// <summary>Language of a new profile until the user picks one (<c>my</c> or <c>en</c>).</summary>
    [Required, RegularExpression("^(my|en)$")] public string DefaultLanguage { get; set; } = "my";

    /// <summary>User-perceived characters (grapheme clusters), not bytes.</summary>
    [Range(10, 100)] public int DisplayNameMaxLength { get; set; } = 50;

    /// <summary>
    /// The version of the terms of use members must have accepted before they post, upload or write (ADR-0031). Raise it when the
    /// terms change in meaning: everybody is asked again. 0 = nobody is asked.
    /// </summary>
    [Range(0, 10_000)] public int TermsVersion { get; set; }

    [Range(1, 5000)] public int MaxBlocks { get; set; } = 500;

    /// <summary>Days between a deletion request and the deletion; the user can cancel meanwhile. At most 30 (DATABASE_DESIGN §7).</summary>
    [Range(0, 30)] public int DeletionGraceDays { get; set; } = 14;

    /// <summary>
    /// With an undecided urgent report against the person, the deletion waits for the decision, but at most this many days
    /// after the request (ADR-0020, K-160).
    /// </summary>
    [Range(0, 30)] public int DeletionHoldMaxDays { get; set; } = 30;

    [Range(1, 1440)] public int DeletionHoldRecheckMinutes { get; set; } = 60;

    /// <summary>Runs the deletion worker in this process (Core.Api).</summary>
    public bool DeletionWorkerEnabled { get; set; } = true;

    [Range(5, 86_400)] public int DeletionCheckSeconds { get; set; } = 300;

    [Range(1, 500)] public int DeletionBatchSize { get; set; } = 50;

    /// <summary>
    /// Registrations whose e-mail address is not confirmed after this many days are deleted. 0 = never. The privacy
    /// notice names the number: change both together.
    /// </summary>
    [Range(0, 365)] public int UnconfirmedAccountDays { get; set; } = 7;

    [Range(1, 1440)] public int UnconfirmedAccountCheckMinutes { get; set; } = 60;

    public Language Default => DefaultLanguage == "en" ? Language.En : Language.My;
}

/// <summary>Whether staff still have to decide an urgent report against the person (the host asks the Admin module).</summary>
public interface IAccountDeletionHold
{
    Task<bool> IsHeldAsync(Guid userId, CancellationToken cancellationToken);
}

public sealed class NoAccountDeletionHold : IAccountDeletionHold
{
    public Task<bool> IsHeldAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(false);
}

/// <summary>Who a message about a deletion is for, and in which language.</summary>
public sealed record DeletionNotice(Guid UserId, Language Language, bool Suspended);

/// <summary>
/// Tells the person by e-mail that a deletion was asked for and that it is done (the host sends). Nothing here may stop
/// or delay a deletion: implementations queue and never throw.
/// </summary>
public interface IAccountDeletionNotices
{
    void Requested(DeletionNotice notice, DateTimeOffset scheduledFor, DateTimeOffset latest);

    /// <summary>The confirmed address, read before the account is erased; null when unknown. Never store or log it.</summary>
    Task<string?> AddressAsync(Guid userId, CancellationToken cancellationToken);

    void Finished(DeletionNotice notice, string address);
}

public sealed class NoAccountDeletionNotices : IAccountDeletionNotices
{
    public void Requested(DeletionNotice notice, DateTimeOffset scheduledFor, DateTimeOffset latest)
    {
    }

    public Task<string?> AddressAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult<string?>(null);

    public void Finished(DeletionNotice notice, string address)
    {
    }
}

/// <summary>An account whose deletion finished: kept (user ID and dates only) so a token issued before the deletion cannot recreate the profile.</summary>
public sealed record DeletedAccount(Guid UserId, DateTimeOffset RequestedAt, DateTimeOffset DeletedAt);

public interface IProfileRepository
{
    Task<UserProfile?> FindAsync(Guid userId, bool lockForUpdate, CancellationToken cancellationToken);

    Task<bool> IsDeletedAsync(Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<UserBlock>> ListBlocksAsync(Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> DueForDeletionAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken);

    /// <summary>Profiles with a pending, not yet started deletion whose listings are not hidden yet (a failed hide to retry).</summary>
    Task<IReadOnlyList<Guid>> PendingListingHideAsync(int limit, CancellationToken cancellationToken);

    /// <summary>Profile user IDs after <paramref name="after"/> in ID order (keyset paging for operator commands).</summary>
    Task<IReadOnlyList<Guid>> ListUserIdsAsync(Guid after, int limit, CancellationToken cancellationToken);

    void Add(UserProfile profile);

    void Remove(UserProfile profile);

    void AddBlock(UserBlock block);

    void RemoveBlock(UserBlock block);

    /// <summary>Account deletion: other people's blocks that name the user (they match nothing any more, K-52).</summary>
    Task<int> RemoveBlocksNamingAsync(Guid userId, CancellationToken cancellationToken);

    void AddDeleted(DeletedAccount account);

    void AddOutbox(OutboxMessage message);
}

/// <summary>Runs one command in a transaction and commits it.</summary>
public interface IProfileUnitOfWork
{
    /// <exception cref="ProfileConflictException">A concurrent command created or changed the same profile; retry.</exception>
    Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken);
}

/// <summary>A concurrent command won (same profile created twice, or changed meanwhile).</summary>
public sealed class ProfileConflictException : Exception
{
    public ProfileConflictException()
    {
    }

    public ProfileConflictException(string message)
        : base(message)
    {
    }

    public ProfileConflictException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Administration of the identity provider (Keycloak) through its service account.</summary>
public interface IIdentityProviderAdmin
{
    /// <summary>Deletes the user; a user that no longer exists counts as deleted.</summary>
    Task DeleteUserAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Ends every session of the user ("sign out of all devices"); refresh tokens stop working.</summary>
    Task SignOutEverywhereAsync(Guid userId, CancellationToken cancellationToken);
}

/// <summary>
/// Turns an account's sign-in on or off at the identity provider (Phase 20 suspensions, ADR-0018). Separate from
/// <see cref="IIdentityProviderAdmin"/> so account deletion does not depend on it.
/// </summary>
public interface IIdentityAccountSwitch
{
    /// <summary>Enables or disables the user; a user that no longer exists is ignored.</summary>
    Task SetEnabledAsync(Guid userId, bool enabled, CancellationToken cancellationToken);

    /// <summary>The user's e-mail address, or null when the user does not exist or has none. Never log it.</summary>
    Task<string?> EmailAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>The account with exactly this address (any case), confirmed or not; null when there is none. Never log it.</summary>
    Task<Guid?> FindByEmailAsync(string email, CancellationToken cancellationToken);

    /// <summary>The user's effective realm roles, or null when the user does not exist.</summary>
    Task<IReadOnlyList<string>?> RealmRolesAsync(Guid userId, CancellationToken cancellationToken);
}

/// <summary>What moderators see of an account (Phase 20). Null fields are unknown or not set.</summary>
public sealed record AccountSummaryView(
    Guid UserId,
    bool HasProfile,
    bool Deleted,
    string? DisplayName,
    Language? Language,
    DateTimeOffset? CreatedAt,
    DateTimeOffset? DeletionScheduledFor,
    DateTimeOffset? SuspendedAt,
    AdvertiserKind? AdvertiserKind,
    bool HasCeaNumber,
    int BlockCount);

/// <summary>The advertiser of a listing, through the Listing module API (BOUNDED_CONTEXTS.md §4 rule 3).</summary>
public interface IListingAdvertiserLookup
{
    /// <summary>Null when the listing does not exist or was never published (drafts are private).</summary>
    Task<Guid?> FindAdvertiserAsync(Guid listingId, CancellationToken cancellationToken);
}

/// <summary>
/// Another module's part in closing an account, called in-process by the Profile module (ADR-0011). Both calls must
/// be idempotent: they are repeated after a failure.
/// </summary>
public interface IAccountClosureParticipant
{
    /// <summary>Right after a deletion request (for listings: hide the public ones).</summary>
    Task OnDeletionRequestedAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>When the grace period is over, before the identity is deleted (for listings: close all of them).</summary>
    Task OnAccountDeletingAsync(Guid userId, CancellationToken cancellationToken);
}

/// <summary>An integration event row for <c>profile.outbox</c> (ADR-0005, DOMAIN_EVENTS.md).</summary>
public sealed record OutboxMessage(
    Guid Id,
    string EventType,
    int EventVersion,
    Guid AggregateId,
    long AggregateVersion,
    string Priority,
    string Payload,
    DateTimeOffset OccurredAt);

/// <summary>ListingsHidden is false while hiding the user's listings has not succeeded yet (the worker retries it).</summary>
public sealed record DeletionView(DateTimeOffset RequestedAt, DateTimeOffset ScheduledFor, bool ListingsHidden);

public sealed record ProfileView(
    string? DisplayName,
    Language Language,
    Appearance Appearance,
    NotificationPreferences Notifications,
    DateTimeOffset? MarketingConsentAt,
    DeletionView? Deletion,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public static ProfileView From(UserProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return new ProfileView(
            profile.DisplayName,
            profile.Language,
            profile.Appearance,
            profile.Notifications,
            profile.MarketingConsentAt,
            profile is { DeletionRequestedAt: { } requested, DeletionScheduledFor: { } scheduled } ? new DeletionView(requested, scheduled, profile.DeletionListingsHiddenAt is not null) : null,
            profile.CreatedAt,
            profile.UpdatedAt);
    }
}

/// <summary>RequiredVersion 0 = no terms are required on this server.</summary>
public sealed record TermsView(int RequiredVersion, int? AcceptedVersion, DateTimeOffset? AcceptedAt);

public sealed record NotificationPatch(bool? SavedSearchAlerts, bool? Messages, bool? ListingReminders);

/// <summary>A partial update: null means "unchanged", except <see cref="DisplayName"/> when <see cref="SetDisplayName"/> is true (null clears it).</summary>
public sealed record ProfileUpdate(
    bool SetDisplayName = false,
    string? DisplayName = null,
    Language? Language = null,
    Appearance? Appearance = null,
    NotificationPatch? Notifications = null,
    bool? MarketingConsent = null);

public sealed record BlockView(Guid BlockId, Guid? ListingId, DateTimeOffset CreatedAt);

public sealed record DeletionRunResult(int Deleted, int Failed);
