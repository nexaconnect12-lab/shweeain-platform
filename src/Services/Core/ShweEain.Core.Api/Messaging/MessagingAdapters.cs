using Microsoft.AspNetCore.SignalR;
using ShweEain.BuildingBlocks.Infrastructure.Persistence;
using ShweEain.Listing.Application;
using ShweEain.Messaging.Application;
using ShweEain.Messaging.Domain;
using ShweEain.Profile.Application;
using ShweEain.Profile.Domain;
using ShweEain.Wanted.Application;

namespace ShweEain.Core.Api.Messaging;

// Messaging meets the other modules only through its ports; these adapters translate (ADR-0011 pattern, ADR-0017).

/// <summary>Listing and Wanted → Messaging: what a conversation can be about, and who owns it.</summary>
internal sealed class MessagingSubjects(ListingService listings, WantedService wanted) : IMessagingSubjects
{
    public async Task<ListingSubject?> FindLiveListingAsync(Guid listingId, CancellationToken cancellationToken)
    {
        var result = await listings.GetPublicListingAsync(listingId, cancellationToken).ConfigureAwait(false);
        if (result is not { Outcome: PublicListingOutcome.Found, Listing: { } listing })
        {
            return null;
        }

        var kinds = listing.ContactChannels.ToHashSet(StringComparer.Ordinal);
        return new ListingSubject(listing.Snapshot.AdvertiserId, kinds.Contains(MessagingService.InAppChat), kinds, listing.Snapshot.TitleEn, listing.Snapshot.TitleMy);
    }

    public async Task<RequestSubject?> FindActiveRequestAsync(Guid requestId, CancellationToken cancellationToken) =>
        await wanted.FindMessageTargetAsync(requestId, cancellationToken).ConfigureAwait(false) is { } target
            ? new RequestSubject(target.OwnerId, target.OffersChat)
            : null;
}

/// <summary>
/// Profile → Messaging: blocks either way. Reading uses the repository port; blocking goes through ProfileService (it
/// writes the Search replica's event). Neither depends on Messaging, so there is no cycle with account closure.
/// </summary>
internal sealed class MessagingBlocks(IProfileRepository profiles, ProfileService profileService) : IMessagingBlocks
{
    public async Task<bool> IsBlockedEitherWayAsync(Guid userId, Guid otherId, CancellationToken cancellationToken) =>
        (await profiles.ListBlocksAsync(userId, cancellationToken).ConfigureAwait(false)).Any(b => b.BlockedUserId == otherId)
        || (await profiles.ListBlocksAsync(otherId, cancellationToken).ConfigureAwait(false)).Any(b => b.BlockedUserId == userId);

    public async Task BlockAsync(Guid userId, Guid otherId, Guid? sourceListingId, CancellationToken cancellationToken)
    {
        try
        {
            await profileService.BlockUserAsync(userId, otherId, sourceListingId, null, cancellationToken).ConfigureAwait(false);
        }
        catch (ProfileDomainException e) when (e.Code == "profile.block_limit")
        {
            throw new MessagingDomainException("messaging.block_limit", e.Message);
        }
    }
}

/// <summary>Profile → Messaging: an account whose deletion is pending or done, or that is suspended (Phase 20), cannot write (INV-11).</summary>
internal sealed class MessagingMembers(IProfileRepository profiles) : IMessagingMembers
{
    public async Task<bool> IsClosingAccountAsync(Guid userId, CancellationToken cancellationToken) =>
        await profiles.FindAsync(userId, lockForUpdate: false, cancellationToken).ConfigureAwait(false) is { } profile
            ? profile.Restricted
            : await profiles.IsDeletedAsync(userId, cancellationToken).ConfigureAwait(false);
}

/// <summary>
/// Profile → Messaging: an advertiser's contact channels that are verified and that the advertiser agreed to show on
/// listings (Phase 12 consent, FR-MSG-03). Values are returned to the caller only, never logged.
/// </summary>
internal sealed class MessagingContacts(IAdvertiserRepository advertisers) : IMessagingContacts
{
    public async Task<IReadOnlyList<ShownContact>> ShownContactsAsync(Guid advertiserId, CancellationToken cancellationToken) =>
        [.. (await advertisers.ListContactsAsync(advertiserId, cancellationToken).ConfigureAwait(false))
            .Where(c => c.VisibleToTenants)
            .OrderBy(c => c.Kind)
            .Select(c => new ShownContact(EnumText.ToText(c.Kind), c.Value))];
}

/// <summary>
/// Account deletion (FR-ACC-05): requested → nothing to do (writing is refused through <see cref="MessagingMembers"/>);
/// deleted → the person's conversations, reveals and reports are removed. Uses the repository, not MessagingService,
/// which depends on ProfileService (blocking) and so would form a cycle.
/// </summary>
internal sealed class MessagingAccountClosure(IMessagingRepository repository, IMessagingUnitOfWork unitOfWork) : IAccountClosureParticipant
{
    public Task OnDeletionRequestedAsync(Guid userId, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task OnAccountDeletingAsync(Guid userId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            await repository.RemoveAllOfAsync(userId, ct).ConfigureAwait(false);
            return true;
        }, cancellationToken);
}

/// <summary>
/// Sends committed changes to the participants' connected apps through the hub. Failures are logged only, and the
/// request's cancellation is not passed on: the change is already saved, so the caller must still get its answer.
/// </summary>
internal sealed partial class HubLiveNotifier(IHubContext<MessagingHub> hub, MessagingOptions options, ILogger<HubLiveNotifier> logger) : IMessagingLiveNotifier
{
    public async Task MessageAsync(Guid senderId, Guid recipientId, Message message, Message? replyTo, CancellationToken cancellationToken)
    {
        await SendAsync(senderId, "message", MessageResponse.From(MessageView.From(message, senderId, replyTo, options))).ConfigureAwait(false);
        await SendAsync(recipientId, "message", MessageResponse.From(MessageView.From(message, recipientId, replyTo, options))).ConfigureAwait(false);
    }

    public Task ReadAsync(Guid recipientId, Guid conversationId, long seq, CancellationToken cancellationToken) =>
        SendAsync(recipientId, "read", new ReadEvent(conversationId, seq));

    public async Task ReactionAsync(Guid userId, Guid otherId, Message message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        foreach (var viewer in new[] { userId, otherId })
        {
            await SendAsync(viewer, "reaction", new ReactionEvent(
                message.ConversationId, message.Id, MessageResponse.Text(message.ReactionOf(viewer)), MessageResponse.Text(message.ReactionOfOtherThan(viewer)))).ConfigureAwait(false);
        }
    }

    public async Task ChangedAsync(Guid senderId, Guid recipientId, Message message, Message? replyTo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        foreach (var viewer in new[] { senderId, recipientId }.Where(v => !message.IsHiddenFor(v)))
        {
            await SendAsync(viewer, "changed", MessageResponse.From(MessageView.From(message, viewer, replyTo, options))).ConfigureAwait(false);
        }
    }

    public Task HiddenAsync(Guid userId, Guid conversationId, Guid messageId, CancellationToken cancellationToken) =>
        SendAsync(userId, "hidden", new HiddenEvent(conversationId, messageId));

    private async Task SendAsync(Guid userId, string target, object update)
    {
        try
        {
            await hub.Clients.User(userId.ToString()).SendAsync(target, update, CancellationToken.None).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // The change is saved; a lost live update is recovered by refreshing.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogSendFailed(logger, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A live messaging update could not be sent.")]
    private static partial void LogSendFailed(ILogger logger, Exception exception);
}

internal sealed record ReadEvent(Guid ConversationId, long Seq);

internal sealed record ReactionEvent(Guid ConversationId, Guid MessageId, string? MyReaction, string? OtherReaction);

internal sealed record HiddenEvent(Guid ConversationId, Guid MessageId);
