using System.Globalization;
using ShweEain.Messaging.Domain;

namespace ShweEain.Messaging.Application;

/// <summary>
/// Chat about listings and Room Wanted requests, reports and contact reveals (FR-MSG-01..03, ADR-0017). Every call is
/// made by a signed-in person and sees only conversations they take part in: a conversation of someone else is
/// "not found", never "forbidden", so IDs cannot be probed.
/// </summary>
public sealed class MessagingService(
    IMessagingRepository repository,
    IMessagingUnitOfWork unitOfWork,
    IMessagingSubjects subjects,
    IMessagingBlocks blocks,
    IMessagingMembers members,
    IMessagingContacts contacts,
    IMessagingLiveNotifier live,
    MessagingOptions options,
    TimeProvider clock)
{
    public const string InAppChat = "in_app_chat";

    private static readonly TimeSpan Day = TimeSpan.FromDays(1);

    private TimeSpan NotifyAgainAfter => TimeSpan.FromMinutes(options.NotifyAgainAfterMinutes);

    /// <summary>
    /// Sends the first message about a subject. A conversation the person already started about it is reused (the
    /// message is added there). Starting needs a verified email address and counts towards the daily limit.
    /// </summary>
    public async Task<StartResult> StartAsync(Guid userId, bool emailVerified, SubjectKind kind, Guid subjectId, string? body, CancellationToken cancellationToken)
    {
        var text = MessageText.Create(body, options.MaxMessageLength);
        await EnsureActiveAsync(userId, cancellationToken).ConfigureAwait(false);
        if (await repository.FindBySubjectAsync(kind, subjectId, userId, cancellationToken).ConfigureAwait(false) is { } existing)
        {
            var sent = await SendAsync(userId, existing.Id, text, cancellationToken).ConfigureAwait(false);
            return new StartResult(sent.Conversation, sent.Message, Created: false);
        }

        if (!emailVerified)
        {
            throw new MessagingDomainException("messaging.email_unverified", "Verify your email address before you message someone.");
        }

        var (ownerId, titleEn, titleMy) = await ResolveSubjectAsync(kind, subjectId, cancellationToken).ConfigureAwait(false);
        if (ownerId == userId)
        {
            throw new MessagingDomainException("messaging.own_subject", "You cannot start a conversation about your own ad.");
        }

        if (await blocks.IsBlockedEitherWayAsync(userId, ownerId, cancellationToken).ConfigureAwait(false))
        {
            throw new MessagingDomainException("messaging.blocked", "You cannot message this person.");
        }

        Conversation conversation;
        Message message;
        try
        {
            (conversation, message) = await StartNewAsync(userId, kind, subjectId, ownerId, titleEn, titleMy, text, cancellationToken).ConfigureAwait(false);
        }
        catch (MessagingDomainException e) when (e.Code == "messaging.conflict")
        {
            // Started in parallel a moment ago (a double tap, a second phone): the message goes to that conversation.
            var raced = await repository.FindBySubjectAsync(kind, subjectId, userId, cancellationToken).ConfigureAwait(false);
            if (raced is null)
            {
                throw;
            }

            var sent = await SendAsync(userId, raced.Id, text, cancellationToken).ConfigureAwait(false);
            return new StartResult(sent.Conversation, sent.Message, Created: false);
        }

        await live.MessageAsync(conversation.StarterId, conversation.OwnerId, message, cancellationToken).ConfigureAwait(false);
        return new StartResult(View(conversation, userId, message, canSend: true), MessageView.From(message, userId), Created: true);
    }

    private Task<(Conversation Conversation, Message Message)> StartNewAsync(Guid userId, SubjectKind kind, Guid subjectId, Guid ownerId, string? titleEn, string? titleMy, MessageText text, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            await repository.LockUserAsync(userId, ct).ConfigureAwait(false);
            var now = clock.GetUtcNow();
            if (await repository.FindBySubjectAsync(kind, subjectId, userId, ct).ConfigureAwait(false) is not null)
            {
                throw new MessagingDomainException("messaging.conflict", "The conversation was just started.");
            }

            if (await repository.CountStartedSinceAsync(userId, now - Day, ct).ConfigureAwait(false) >= options.NewConversationsPerDay)
            {
                throw new MessagingDomainException("messaging.daily_limit", $"You can start at most {options.NewConversationsPerDay} conversations a day.");
            }

            var started = Conversation.Start(Guid.CreateVersion7(now), kind, subjectId, userId, ownerId, titleEn, titleMy, now);
            repository.AddConversation(started);
            var (first, notify) = started.Append(Guid.CreateVersion7(now), userId, text, now, NotifyAgainAfter);
            repository.AddMessage(first);
            if (notify)
            {
                repository.AddOutbox(MessagingEvents.MessageReceived(started, ownerId, now));
            }

            return (started, first);
        }, cancellationToken);

    /// <summary>Adds a message to a conversation the person takes part in; refused across a block either way.</summary>
    public Task<(ConversationView Conversation, MessageView Message)> SendAsync(Guid userId, Guid conversationId, string? body, CancellationToken cancellationToken) =>
        SendAsync(userId, conversationId, MessageText.Create(body, options.MaxMessageLength), cancellationToken);

    public async Task<ConversationPage> ListAsync(Guid userId, string? cursor, CancellationToken cancellationToken)
    {
        var (beforeAt, beforeId) = ParseCursor(cursor);
        var size = options.ConversationPageSize;
        var page = await repository.ListConversationsAsync(userId, beforeAt, beforeId, size + 1, cancellationToken).ConfigureAwait(false);
        var items = page.Take(size).ToList();
        var last = await repository.LastMessagesAsync([.. items.Select(c => c.Id)], cancellationToken).ConfigureAwait(false);
        var views = items.Select(c => View(c, userId, last.GetValueOrDefault(c.Id), canSend: null)).ToList();
        var next = page.Count > size ? Cursor(items[^1]) : null;
        return new ConversationPage(views, next);
    }

    /// <summary>The conversation the person already started about a listing or request (also one they hid), or null.</summary>
    public async Task<Guid?> FindStartedAsync(Guid userId, SubjectKind kind, Guid subjectId, CancellationToken cancellationToken) =>
        (await repository.FindBySubjectAsync(kind, subjectId, userId, cancellationToken).ConfigureAwait(false))?.Id;

    /// <summary>Whether the person started a conversation about the ad or opened its contact details (kept a year, ADR-0019).</summary>
    public async Task<bool> HasContactedAsync(Guid userId, SubjectKind kind, Guid subjectId, CancellationToken cancellationToken) =>
        await repository.FindBySubjectAsync(kind, subjectId, userId, cancellationToken).ConfigureAwait(false) is not null
        || (kind == SubjectKind.Listing && await repository.FindRevealAsync(userId, subjectId, cancellationToken).ConfigureAwait(false) is not null);

    /// <summary>The conversation and its messages before <paramref name="beforeSeq"/>, newest first; null when not the caller's.</summary>
    public async Task<MessagePage?> GetMessagesAsync(Guid userId, Guid conversationId, long? beforeSeq, CancellationToken cancellationToken)
    {
        var conversation = await repository.FindConversationAsync(conversationId, false, cancellationToken).ConfigureAwait(false);
        if (conversation is null || !conversation.Involves(userId))
        {
            return null;
        }

        var size = options.MessagePageSize;
        var messages = await repository.MessagesAsync(conversationId, beforeSeq, size + 1, cancellationToken).ConfigureAwait(false);
        var items = messages.Take(size).ToList();
        var canSend = await CanSendAsync(userId, conversation, cancellationToken).ConfigureAwait(false);
        var newest = beforeSeq is null ? items.FirstOrDefault() : null;
        return new MessagePage(
            View(conversation, userId, newest, canSend),
            [.. items.Select(m => MessageView.From(m, userId))],
            messages.Count > size ? items[^1].Seq : null);
    }

    /// <summary>Marks messages read up to <paramref name="seq"/>; false when the conversation is not the caller's.</summary>
    public async Task<bool> MarkReadAsync(Guid userId, Guid conversationId, long seq, CancellationToken cancellationToken)
    {
        var (found, moved, otherId, readSeq) = await unitOfWork.ExecuteAsync(async ct =>
        {
            var conversation = await repository.FindConversationAsync(conversationId, true, ct).ConfigureAwait(false);
            if (conversation is null || !conversation.Involves(userId))
            {
                return (false, false, Guid.Empty, 0L);
            }

            var changed = conversation.MarkRead(userId, seq);
            return (true, changed, conversation.OtherThan(userId), conversation.ReadSeqOf(userId));
        }, cancellationToken).ConfigureAwait(false);

        if (moved)
        {
            await live.ReadAsync(otherId, conversationId, readSeq, cancellationToken).ConfigureAwait(false);
        }

        return found;
    }

    /// <summary>Hides a conversation from the caller's list until a new message arrives; false when not the caller's.</summary>
    public Task<bool> HideAsync(Guid userId, Guid conversationId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            var conversation = await repository.FindConversationAsync(conversationId, true, ct).ConfigureAwait(false);
            if (conversation is null || !conversation.Involves(userId))
            {
                return false;
            }

            conversation.Hide(userId, clock.GetUtcNow());
            return true;
        }, cancellationToken);

    public Task<long> UnreadTotalAsync(Guid userId, CancellationToken cancellationToken) =>
        repository.UnreadTotalAsync(userId, cancellationToken);

    /// <summary>
    /// Reports a conversation, or one of the other person's messages in it, and blocks the other person when asked.
    /// Returns false when the conversation (or message) is not the caller's to report.
    /// </summary>
    public async Task<bool> ReportAsync(Guid userId, Guid conversationId, Guid? messageId, ReportReason reason, string? details, bool block, CancellationToken cancellationToken)
    {
        await EnsureActiveAsync(userId, cancellationToken).ConfigureAwait(false);
        var otherId = await unitOfWork.ExecuteAsync<Guid?>(async ct =>
        {
            var conversation = await repository.FindConversationAsync(conversationId, false, ct).ConfigureAwait(false);
            if (conversation is null || !conversation.Involves(userId))
            {
                return null;
            }

            var other = conversation.OtherThan(userId);
            await repository.LockUserAsync(userId, ct).ConfigureAwait(false);
            var now = clock.GetUtcNow();
            if (await repository.HasReportAsync(userId, conversationId, messageId, ct).ConfigureAwait(false))
            {
                return other; // already reported: nothing more is stored (the block below still applies)
            }

            if (await repository.CountReportsSinceAsync(userId, now - Day, ct).ConfigureAwait(false) >= options.ReportsPerDay)
            {
                throw new MessagingDomainException("messaging.daily_limit", $"You can make at most {options.ReportsPerDay} reports a day.");
            }

            string? evidence;
            if (messageId is { } id)
            {
                var message = await repository.FindMessageAsync(conversationId, id, ct).ConfigureAwait(false);
                if (message is null || message.SenderId != other)
                {
                    return null;
                }

                evidence = message.Body;
            }
            else
            {
                var latest = await repository.LatestFromAsync(conversationId, other, options.ReportEvidenceMessages, ct).ConfigureAwait(false);
                evidence = latest.Count == 0 ? null : string.Join("\n---\n", latest.OrderBy(m => m.Seq).Select(m => m.Body));
            }

            var report = ConversationReport.Create(Guid.CreateVersion7(now), conversation, userId, messageId, reason, details, evidence, now);
            repository.AddReport(report);
            repository.AddOutbox(MessagingEvents.ReportFiled(report)); // the Admin module opens a case (ADR-0018)
            return other;
        }, cancellationToken).ConfigureAwait(false);

        if (otherId is not { } blockedId)
        {
            return false;
        }

        if (block)
        {
            // The report is kept even if blocking fails (block limit); reporting again adds no second report.
            var conversation = await repository.FindConversationAsync(conversationId, false, cancellationToken).ConfigureAwait(false);
            await blocks.BlockAsync(userId, blockedId, conversation is null ? null : SourceListing(conversation, userId), cancellationToken).ConfigureAwait(false);
        }

        return true;
    }

    /// <summary>Reports by ID with their conversation's subject, for the moderators' report queue (Phase 20, ADR-0018).</summary>
    public Task<IReadOnlyList<ReportRecord>> ReportsAsync(IReadOnlyCollection<Guid> reportIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reportIds);
        return reportIds.Count == 0 ? Task.FromResult<IReadOnlyList<ReportRecord>>([]) : repository.FindReportsAsync(reportIds, cancellationToken);
    }

    /// <summary>
    /// Blocks the other participant (Profile blocks, both ways for messaging); false when the conversation is not the
    /// caller's. The blocked person's ID comes from the conversation, never from the request.
    /// </summary>
    public async Task<bool> BlockAsync(Guid userId, Guid conversationId, CancellationToken cancellationToken)
    {
        var conversation = await repository.FindConversationAsync(conversationId, false, cancellationToken).ConfigureAwait(false);
        if (conversation is null || !conversation.Involves(userId))
        {
            return false;
        }

        await blocks.BlockAsync(userId, conversation.OtherThan(userId), SourceListing(conversation, userId), cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// The listing where the blocked advertiser was met (Profile's meaning of a block's source): only when a tenant
    /// blocks from a conversation about a listing, never the blocker's own listing.
    /// </summary>
    private static Guid? SourceListing(Conversation conversation, Guid blockerId) =>
        conversation.SubjectKind == SubjectKind.Listing && conversation.StarterId == blockerId ? conversation.SubjectId : null;

    /// <summary>
    /// The advertiser's contact channels for a live listing that the advertiser verified, agreed to show and offers on
    /// this listing (FR-MSG-03). Revealing a new listing counts towards the daily limit; the same listing again does not.
    /// </summary>
    public async Task<ContactRevealResult> RevealContactAsync(Guid userId, bool emailVerified, Guid listingId, CancellationToken cancellationToken)
    {
        if (!emailVerified)
        {
            throw new MessagingDomainException("messaging.email_unverified", "Verify your email address before you contact an advertiser.");
        }

        await EnsureActiveAsync(userId, cancellationToken).ConfigureAwait(false);
        var listing = await subjects.FindLiveListingAsync(listingId, cancellationToken).ConfigureAwait(false)
            ?? throw new MessagingDomainException("messaging.subject_unavailable", "This listing is not available.");
        if (listing.AdvertiserId == userId)
        {
            throw new MessagingDomainException("messaging.own_subject", "This is your own listing.");
        }

        if (await blocks.IsBlockedEitherWayAsync(userId, listing.AdvertiserId, cancellationToken).ConfigureAwait(false))
        {
            throw new MessagingDomainException("messaging.blocked", "You cannot contact this advertiser.");
        }

        var shown = (await contacts.ShownContactsAsync(listing.AdvertiserId, cancellationToken).ConfigureAwait(false))
            .Where(c => listing.ContactKinds.Contains(c.Kind))
            .ToList();
        if (shown.Count == 0)
        {
            return new ContactRevealResult([]);
        }

        await unitOfWork.ExecuteAsync(async ct =>
        {
            await repository.LockUserAsync(userId, ct).ConfigureAwait(false);
            var now = clock.GetUtcNow();
            var earlier = await repository.FindRevealAsync(userId, listingId, ct).ConfigureAwait(false);
            if (earlier is not null && earlier.RevealedAt > now - Day)
            {
                return true; // already counted today
            }

            if (await repository.CountRevealsSinceAsync(userId, now - Day, ct).ConfigureAwait(false) >= options.ContactRevealsPerDay)
            {
                throw new MessagingDomainException("messaging.daily_limit", $"You can see the contact details of at most {options.ContactRevealsPerDay} listings a day.");
            }

            if (earlier is not null)
            {
                earlier.Again(now);
            }
            else
            {
                repository.AddReveal(ContactReveal.Create(userId, listingId, listing.AdvertiserId, now));
            }

            return true;
        }, cancellationToken).ConfigureAwait(false);

        return new ContactRevealResult(shown);
    }

    /// <summary>Account deleted: every conversation the person took part in is removed, with their reveals and reports.</summary>
    public Task RemoveAllOfAsync(Guid userId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            await repository.RemoveAllOfAsync(userId, ct).ConfigureAwait(false);
            return true;
        }, cancellationToken);

    private async Task<(ConversationView Conversation, MessageView Message)> SendAsync(Guid userId, Guid conversationId, MessageText text, CancellationToken cancellationToken)
    {
        await EnsureActiveAsync(userId, cancellationToken).ConfigureAwait(false);
        var current = await repository.FindConversationAsync(conversationId, false, cancellationToken).ConfigureAwait(false);
        if (current is null || !current.Involves(userId))
        {
            throw new MessagingDomainException("messaging.not_found", "Conversation not found.");
        }

        var otherId = current.OtherThan(userId);
        var (conversation, message) = await unitOfWork.ExecuteAsync(async ct =>
        {
            var locked = await repository.FindConversationAsync(conversationId, true, ct).ConfigureAwait(false)
                ?? throw new MessagingDomainException("messaging.not_found", "Conversation not found.");

            // Checked after the lock, so a block or account closure that commits first always stops the message.
            if (await blocks.IsBlockedEitherWayAsync(userId, otherId, ct).ConfigureAwait(false)
                || await members.IsClosingAccountAsync(otherId, ct).ConfigureAwait(false))
            {
                throw new MessagingDomainException("messaging.blocked", "You cannot message this person.");
            }

            var now = clock.GetUtcNow();
            var (added, notify) = locked.Append(Guid.CreateVersion7(now), userId, text, now, NotifyAgainAfter);
            repository.AddMessage(added);
            if (notify)
            {
                repository.AddOutbox(MessagingEvents.MessageReceived(locked, otherId, now));
            }

            return (locked, added);
        }, cancellationToken).ConfigureAwait(false);

        await live.MessageAsync(userId, otherId, message, cancellationToken).ConfigureAwait(false);
        return (View(conversation, userId, message, canSend: true), MessageView.From(message, userId));
    }

    private async Task EnsureActiveAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (await members.IsClosingAccountAsync(userId, cancellationToken).ConfigureAwait(false))
        {
            throw new MessagingDomainException("messaging.account_closing", "Your account is being deleted; messaging is closed.");
        }
    }

    private async Task<bool> CanSendAsync(Guid userId, Conversation conversation, CancellationToken cancellationToken)
    {
        var otherId = conversation.OtherThan(userId);
        return !await members.IsClosingAccountAsync(userId, cancellationToken).ConfigureAwait(false)
            && !await members.IsClosingAccountAsync(otherId, cancellationToken).ConfigureAwait(false)
            && !await blocks.IsBlockedEitherWayAsync(userId, otherId, cancellationToken).ConfigureAwait(false);
    }

    private async Task<(Guid OwnerId, string? TitleEn, string? TitleMy)> ResolveSubjectAsync(SubjectKind kind, Guid subjectId, CancellationToken cancellationToken)
    {
        if (kind == SubjectKind.Listing)
        {
            var listing = await subjects.FindLiveListingAsync(subjectId, cancellationToken).ConfigureAwait(false)
                ?? throw new MessagingDomainException("messaging.subject_unavailable", "This listing is not available.");
            return listing.OffersChat
                ? (listing.AdvertiserId, listing.TitleEn, listing.TitleMy)
                : throw new MessagingDomainException("messaging.chat_not_offered", "The advertiser does not take messages in the app for this listing.");
        }

        var request = await subjects.FindActiveRequestAsync(subjectId, cancellationToken).ConfigureAwait(false)
            ?? throw new MessagingDomainException("messaging.subject_unavailable", "This request is not available.");
        return request.OffersChat
            ? (request.OwnerId, null, null)
            : throw new MessagingDomainException("messaging.chat_not_offered", "The poster does not take messages in the app.");
    }

    private ConversationView View(Conversation c, Guid viewerId, Message? last, bool? canSend)
    {
        var preview = last?.Body;
        if (preview is not null && preview.Length > options.PreviewLength)
        {
            preview = preview[..options.PreviewLength];
        }

        return new ConversationView(
            c.Id,
            c.SubjectKind,
            c.SubjectId,
            viewerId == c.StarterId ? "starter" : "owner",
            c.TitleEn,
            c.TitleMy,
            c.LastMessageAt,
            preview,
            last is not null && last.SenderId == viewerId,
            c.UnreadFor(viewerId),
            c.LastSeq,
            c.ReadSeqOf(c.OtherThan(viewerId)),
            canSend);
    }

    private static string Cursor(Conversation c) =>
        string.Create(CultureInfo.InvariantCulture, $"{c.LastMessageAt.UtcTicks}_{c.Id:N}");

    private static (DateTimeOffset? At, Guid? Id) ParseCursor(string? cursor)
    {
        if (string.IsNullOrEmpty(cursor))
        {
            return (null, null);
        }

        var parts = cursor.Split('_');
        if (parts.Length != 2
            || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            || ticks > DateTimeOffset.MaxValue.UtcTicks
            || !Guid.TryParseExact(parts[1], "N", out var id))
        {
            throw new MessagingDomainException("messaging.invalid_cursor", "The cursor is not valid.");
        }

        return (new DateTimeOffset(ticks, TimeSpan.Zero), id);
    }
}
