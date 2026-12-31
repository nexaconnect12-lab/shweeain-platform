using ShweEain.Messaging.Application;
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
            ? profile.Restricted
            : await profiles.IsDeletedAsync(userId, cancellationToken).ConfigureAwait(false);
}

/// <summary>Messaging → Notification: the message a push shows. The log never holds its text.</summary>
internal sealed partial class NotificationMessageDirectory(MessagingService messaging, ILogger<NotificationMessageDirectory> logger) : INotificationMessageDirectory
{
    public async Task<string?> NewestUnreadAsync(Guid userId, Guid conversationId, CancellationToken cancellationToken)
    {
        try
        {
            return await messaging.NewestUnreadAsync(userId, conversationId, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The push is already claimed: better one without the text than none.
            LogUnreadable(logger, ex, conversationId);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A push goes out without the message of conversation {ConversationId}.")]
    private static partial void LogUnreadable(ILogger logger, Exception exception, Guid conversationId);
}

/// <summary>Account deletion (FR-ACC-05): requested → no more pushes; deleted → inbox, preferences and devices removed.</summary>
internal sealed class NotificationAccountClosure(NotificationService notifications) : IAccountClosureParticipant
{
    public Task OnDeletionRequestedAsync(Guid userId, CancellationToken cancellationToken) => notifications.StopPushesAsync(userId, cancellationToken);

    public Task OnAccountDeletingAsync(Guid userId, CancellationToken cancellationToken) => notifications.RemoveAllOfAsync(userId, cancellationToken);
}
