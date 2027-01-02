using System.Text.Json;
using ShweEain.Admin.Application;
using ShweEain.Admin.Domain;
using ShweEain.Listing.Application;
using ShweEain.Messaging.Application;
using ShweEain.Notification.Application;
using ShweEain.Notification.Domain;
using ShweEain.Profile.Application;
using ShweEain.Profile.Infrastructure;
using ShweEain.Wanted.Application;
using ConversationSubject = ShweEain.Messaging.Domain.SubjectKind;

namespace ShweEain.Core.Api.Admin;

// The Admin module meets the other modules only through its ports; these adapters translate (ADR-0011 pattern, ADR-0018).

/// <summary>Listing, Wanted and Messaging → Admin: whose ad it is, whether people see it now, and who had contact about it.</summary>
internal sealed class AdminSubjects(ListingService listings, WantedService wanted, MessagingService messaging) : IAdminSubjects
{
    public async Task<ReportSubject?> FindListingAsync(Guid listingId, CancellationToken cancellationToken) =>
        await listings.GetPublicListingAsync(listingId, cancellationToken).ConfigureAwait(false) is { Outcome: PublicListingOutcome.Found, Listing: { } listing }
            ? new ReportSubject(listing.Snapshot.AdvertiserId, Visible: true)
            : Hidden(await listings.AdvertiserOfAsync(listingId, cancellationToken).ConfigureAwait(false));

    public async Task<ReportSubject?> FindRequestAsync(Guid requestId, CancellationToken cancellationToken) =>
        await wanted.FindMessageTargetAsync(requestId, cancellationToken).ConfigureAwait(false) is { } target
            ? new ReportSubject(target.OwnerId, Visible: true)
            : Hidden(await wanted.PosterOfAsync(requestId, cancellationToken).ConfigureAwait(false));

    public Task<bool> HasContactedAsync(Guid userId, ReportSubjectKind kind, Guid subjectId, CancellationToken cancellationToken) =>
        messaging.HasContactedAsync(
            userId, kind == ReportSubjectKind.Listing ? ConversationSubject.Listing : ConversationSubject.WantedRequest, subjectId, cancellationToken);

    private static ReportSubject? Hidden(Guid? ownerId) => ownerId is { } owner ? new ReportSubject(owner, Visible: false) : null;
}

/// <summary>Profile → Admin: an account that is closing, deleted or suspended cannot file reports.</summary>
internal sealed class AdminMembers(IProfileRepository profiles) : IAdminMembers
{
    public async Task<bool> IsRestrictedAsync(Guid userId, CancellationToken cancellationToken) =>
        await profiles.FindAsync(userId, lockForUpdate: false, cancellationToken).ConfigureAwait(false) is { } profile
            ? profile.Restricted
            : await profiles.IsDeletedAsync(userId, cancellationToken).ConfigureAwait(false);
}

/// <summary>
/// Admin → Profile, Listing, Wanted and Keycloak: applies a suspension. The profile flag goes first (every write path
/// checks it at once), then content is hidden (live listings paused, open requests closed), then sign-in is disabled
/// and every session ended, so the remaining access token lapses within its 5-minute lifetime. Lifting turns the flag
/// and sign-in back on; paused listings stay paused for the person to resume, and closed requests stay closed.
/// Every step is idempotent, so a failed run is simply repeated.
/// The sign-in of a staff member cannot be changed from here (T-90): the suspension still closes the portal and every
/// write path at once, and <c>infrastructure/server/remove-staff.sh</c> takes the role away and ends the sessions.
/// </summary>
internal sealed partial class AdminAccountActions(
    AccountStandingService standing,
    ListingService listings,
    WantedService wanted,
    IIdentityAccountSwitch identitySwitch,
    IIdentityProviderAdmin identity,
    BlockedIdentities blocked,
    ILogger<AdminAccountActions> logger) : IAdminAccountActions
{
    public Task<IReadOnlyList<string>?> RealmRolesAsync(Guid userId, CancellationToken cancellationToken) => identitySwitch.RealmRolesAsync(userId, cancellationToken);

    public async Task SuspendAsync(Guid userId, CancellationToken cancellationToken)
    {
        await standing.SetSuspendedAsync(userId, true, cancellationToken).ConfigureAwait(false);
        await listings.WithdrawAdvertiserAsync(userId, cancellationToken).ConfigureAwait(false);
        await wanted.HideAllOfAsync(userId, cancellationToken).ConfigureAwait(false);
        try
        {
            await identitySwitch.SetEnabledAsync(userId, false, cancellationToken).ConfigureAwait(false);
            await identity.SignOutEverywhereAsync(userId, cancellationToken).ConfigureAwait(false);
        }
        catch (StaffAccountProtectedException)
        {
            StaffSignInKept(logger, userId);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Staff account {UserId} is suspended, but can still sign in: run remove-staff.sh on the server.")]
    private static partial void StaffSignInKept(ILogger logger, Guid userId);

    public async Task LiftAsync(Guid userId, CancellationToken cancellationToken)
    {
        await blocked.ForgetAsync(userId, cancellationToken).ConfigureAwait(false);
        await identitySwitch.SetEnabledAsync(userId, true, cancellationToken).ConfigureAwait(false);
        await standing.SetSuspendedAsync(userId, false, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Admin → Profile: an undecided urgent report delays the account deletion (ADR-0020, K-160).</summary>
internal sealed class UrgentReportHold(IAdminRetention cases) : IAccountDeletionHold
{
    public Task<bool> IsHeldAsync(Guid userId, CancellationToken cancellationToken) => cases.HasOpenUrgentCaseAsync(userId, cancellationToken);
}

/// <summary>Keycloak → Admin: the address behind an account, only to make its one-way code (ADR-0019).</summary>
internal sealed class AccountEmails(IIdentityAccountSwitch identity) : IAccountEmails
{
    public Task<string?> FindAsync(Guid userId, CancellationToken cancellationToken) => identity.EmailAsync(userId, cancellationToken);
}

/// <summary>
/// Account deletion: the person's reports stay with their cases, without them as the reporter; a suspended person's
/// e-mail address is kept as a one-way code only.
/// </summary>
internal sealed class AdminAccountClosure(BlockedIdentities blocked) : IAccountClosureParticipant
{
    public Task OnDeletionRequestedAsync(Guid userId, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task OnAccountDeletingAsync(Guid userId, CancellationToken cancellationToken) => blocked.OnAccountDeletingAsync(userId, cancellationToken);
}

/// <summary>
/// Admin → Notification: tells the advertiser that an ad was rejected or removed, that a photo was taken out (<c>photo_removed</c>), or what an appeal changed (<c>restored</c>,
/// <c>appeal_declined</c>), with the reason code (the app shows it in the person's language). Best effort: the decision stands even if the notice cannot be recorded.
/// </summary>
internal sealed partial class ModerationNotices(NotificationService notifications, TimeProvider clock, ILogger<ModerationNotices> logger)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task SendAsync(Guid userId, ReportSubjectKind kind, Guid subjectId, string decision, ModerationReason reason, CancellationToken cancellationToken)
    {
        var data = kind == ReportSubjectKind.Listing
            ? JsonSerializer.Serialize(new { SubjectKind = "listing", ListingId = subjectId, Decision = decision, Reason = AdminCodes.Of(reason) }, Json)
            : JsonSerializer.Serialize(new { SubjectKind = "wanted_request", RequestId = subjectId, Decision = decision, Reason = AdminCodes.Of(reason) }, Json);
        try
        {
            await notifications.RecordAsync(new IncomingNotification(Guid.CreateVersion7(clock.GetUtcNow()), userId, NotificationKind.ModerationNotice, data, Daily: false), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogNoticeFailed(logger, ex, subjectId);
        }
    }

    [LoggerMessage(EventId = 2001, Level = LogLevel.Error, Message = "The moderation notice about {SubjectId} could not be recorded.")]
    private static partial void LogNoticeFailed(ILogger logger, Exception exception, Guid subjectId);
}
