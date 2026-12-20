using ShweEain.Notification.Application;
using ShweEain.Profile.Application;

namespace ShweEain.Core.Api.Notifications;

/// <summary>
/// Profile → Notification: nothing new is recorded for an account whose deletion is pending or done (INV-11). An alert
/// can arrive after the deletion (Search learns of it later, or the message waited in a retry queue); the deleted-account
/// record catches those. A member with no profile row yet is not closing.
/// </summary>
/// <remarks>Uses the Profile repository port, not ProfileService, which depends on Notification through account closure.</remarks>
internal sealed class NotificationMemberDirectory(IProfileRepository profiles) : INotificationMemberDirectory
{
    public async Task<bool> IsClosingAccountAsync(Guid userId, CancellationToken cancellationToken) =>
        await profiles.FindAsync(userId, lockForUpdate: false, cancellationToken).ConfigureAwait(false) is { } profile
            ? profile.DeletionPending
            : await profiles.IsDeletedAsync(userId, cancellationToken).ConfigureAwait(false);
}

/// <summary>Account deletion (FR-ACC-05): requested → no more pushes; deleted → inbox, preferences and devices removed.</summary>
internal sealed class NotificationAccountClosure(NotificationService notifications) : IAccountClosureParticipant
{
    public Task OnDeletionRequestedAsync(Guid userId, CancellationToken cancellationToken) => notifications.StopPushesAsync(userId, cancellationToken);

    public Task OnAccountDeletingAsync(Guid userId, CancellationToken cancellationToken) => notifications.RemoveAllOfAsync(userId, cancellationToken);
}
