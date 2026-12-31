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
    IMessagingTextScreen screen,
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
        var text = Text(body);
        await EnsureActiveAsync(userId, cancellationToken).ConfigureAwait(false);
        if (await repository.FindBySubjectAsync(kind, subjectId, userId, cancellationToken).ConfigureAwait(false) is { } existing)
        {
            var sent = await SendAsync(userId, existing.Id, text, null, cancellationToken).ConfigureAwait(false);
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

            var sent = await SendAsync(userId, raced.Id, text, null, cancellationToken).ConfigureAwait(false);
            return new StartResult(sent.Conversation, sent.Message, Created: false);
        }

        await live.MessageAsync(conversation.StarterId, conversation.OwnerId, message, null, cancellationToken).ConfigureAwait(false);
        return new StartResult(View(conversation, userId, message, canSend: true), MessageView.From(message, userId, null, options), Created: true);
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

    /// <summary>
    /// Adds a message to a conversation the person takes part in, as an answer to <paramref name="replyToId"/> when given;
    /// refused across a block either way.
    /// </summary>
    public Task<(ConversationView Conversation, MessageView Message)> SendAsync(Guid userId, Guid conversationId, string? body, Guid? replyToId, CancellationToken cancellationToken) =>
        SendAsync(userId, conversationId, Text(body), replyToId, cancellationToken);

    /// <summary>A text that may be sent: neither too long nor with an offensive word.</summary>
    private MessageText Text(string? body)
    {
        var text = MessageText.Create(body, options.MaxMessageLength);
        return screen.IsOffensive(body) ? throw new MessagingDomainException("messaging.message_offensive", "The message has a word that is not allowed.") : text;
    }

    /// <summary>
    /// Sets the person's reaction to a message, or removes it (null). It notifies nobody and does not move the
    /// conversation; a reaction cannot be set across a block, but can always be taken back.
    /// </summary>
    public async Task ReactAsync(Guid userId, Guid conversationId, Guid messageId, MessageReaction? reaction, CancellationToken cancellationToken)
    {
        await EnsureActiveAsync(userId, cancellationToken).ConfigureAwait(false);
        var (message, otherId, changed) = await unitOfWork.ExecuteAsync(async ct =>
        {
            var (conversation, found) = await FindOwnMessageAsync(userId, conversationId, messageId, ct).ConfigureAwait(false);
            EnsureNotDeleted(found);
            var other = conversation.OtherThan(userId);
            if (reaction is not null)
            {
                await EnsureReachableAsync(userId, other, ct).ConfigureAwait(false);
            }

            return (found, other, found.React(userId, reaction));
        }, cancellationToken).ConfigureAwait(false);

        if (changed)
        {
            await live.ReactionAsync(userId, otherId, message, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Changes the text of the caller's own message for a short time after sending (<see cref="MessagingOptions.EditMinutes"/>).
    /// It notifies nobody and does not move the conversation; every version is kept for reports.
    /// </summary>
    public async Task<MessageView> EditAsync(Guid userId, Guid conversationId, Guid messageId, string? body, CancellationToken cancellationToken)
    {
        var text = Text(body);
        await EnsureActiveAsync(userId, cancellationToken).ConfigureAwait(false);
        var (message, replyTo, otherId, changed) = await unitOfWork.ExecuteAsync(async ct =>
        {
            var (conversation, found) = await FindSentMessageAsync(userId, conversationId, messageId, ct).ConfigureAwait(false);
            EnsureNotDeleted(found);
            var other = conversation.OtherThan(userId);
            await EnsureReachableAsync(userId, other, ct).ConfigureAwait(false);
            var edit = found.Edit(text, clock.GetUtcNow(), TimeSpan.FromMinutes(options.EditMinutes), options.MaxEditsPerMessage);
            if (edit is not null)
            {
                repository.AddEdit(edit);
            }

            var quoted = found.ReplyToSeq is { } seq ? (await repository.MessagesAtAsync(conversationId, [seq], ct).ConfigureAwait(false)).GetValueOrDefault(seq) : null;
            return (found, quoted, other, edit is not null);
        }, cancellationToken).ConfigureAwait(false);

        if (changed)
        {
            await live.ChangedAsync(userId, otherId, message, replyTo, cancellationToken).ConfigureAwait(false);
        }

        return MessageView.From(message, userId, replyTo, options);
    }

    /// <summary>
    /// "Delete for everyone": the caller's own message, at any time and also across a block; both people then see only that
    /// there was one. The text is kept, unseen, for reports until the conversation is erased.
    /// </summary>
    public async Task DeleteMessageAsync(Guid userId, Guid conversationId, Guid messageId, CancellationToken cancellationToken)
    {
        var (message, otherId, changed) = await unitOfWork.ExecuteAsync(async ct =>
        {
            var (conversation, found) = await FindSentMessageAsync(userId, conversationId, messageId, ct).ConfigureAwait(false);
            return (found, conversation.OtherThan(userId), found.Delete(clock.GetUtcNow()));
        }, cancellationToken).ConfigureAwait(false);
        if (changed)
        {
            await live.ChangedAsync(userId, otherId, message, null, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>The caller's own sent message, to change, with its conversation locked.</summary>
    private async Task<(Conversation Conversation, Message Message)> FindSentMessageAsync(Guid userId, Guid conversationId, Guid messageId, CancellationToken cancellationToken)
    {
        var found = await FindOwnMessageAsync(userId, conversationId, messageId, cancellationToken).ConfigureAwait(false);
        return found.Message.SenderId == userId ? found : throw new MessagingDomainException("messaging.message_not_found", "Message not found.");
    }

    private static void EnsureNotDeleted(Message message)
    {
        if (message.IsDeleted)
        {
            throw new MessagingDomainException("messaging.message_not_found", "The message was deleted.");
        }
    }

    private async Task EnsureReachableAsync(Guid userId, Guid otherId, CancellationToken cancellationToken)
    {
        if (await blocks.IsBlockedEitherWayAsync(userId, otherId, cancellationToken).ConfigureAwait(false)
            || await members.IsClosingAccountAsync(otherId, cancellationToken).ConfigureAwait(false))
        {
            throw new MessagingDomainException("messaging.blocked", "You cannot message this person.");
        }
    }

    /// <summary>What was written, for a report: every version, and whether the sender deleted it for everyone.</summary>
    private static string Evidence(Message message, IEnumerable<MessageEdit> edits) =>
        string.Join('\n', [message.Body, .. edits.Select(e => "[edited] " + e.Body), .. message.IsDeleted ? ["[deleted by the sender]"] : Array.Empty<string>()]);

    /// <summary>"Delete for me": the caller no longer sees the message; the other person still does, and it stays for reports.</summary>
    public async Task HideMessageAsync(Guid userId, Guid conversationId, Guid messageId, CancellationToken cancellationToken)
    {
        await unitOfWork.ExecuteAsync(async ct =>
        {
            var (conversation, message) = await FindOwnMessageAsync(userId, conversationId, messageId, ct).ConfigureAwait(false);
            message.HideFor(userId);
            conversation.MarkRead(userId, message.Seq); // never left unread where it cannot be seen
            return true;
        }, cancellationToken).ConfigureAwait(false);
        await live.HiddenAsync(userId, conversationId, messageId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Marks a message with the caller's star, or takes it away. Only the caller ever sees it.</summary>
    public Task StarAsync(Guid userId, Guid conversationId, Guid messageId, bool starred, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            var (_, message) = await FindOwnMessageAsync(userId, conversationId, messageId, ct).ConfigureAwait(false);
            if (starred)
            {
                EnsureNotDeleted(message);
                message.Star(userId, clock.GetUtcNow());
            }
            else
            {
                message.Unstar(userId);
            }

            return true;
        }, cancellationToken);

    /// <summary>The messages the caller marked with a star, in all their conversations, latest star first.</summary>
    public async Task<StarredPage> StarredAsync(Guid userId, string? cursor, CancellationToken cancellationToken)
    {
        var (beforeAt, beforeId) = ParseCursor(cursor);
        var size = options.StarredPageSize;
        var page = await repository.StarredAsync(userId, beforeAt, beforeId, size + 1, cancellationToken).ConfigureAwait(false);
        var items = page.Take(size).ToList();
        return new StarredPage(
            [.. items.Select(s => new StarredView(s.Conversation.SubjectKind, Role(s.Conversation, userId), s.Conversation.TitleEn, s.Conversation.TitleMy, MessageView.From(s.Message, userId, null, options)))],
            page.Count > size ? Cursor(items[^1].Message.StarredAtOf(userId)!.Value, items[^1].Message.Id) : null);
    }

    /// <summary>A message the caller can see, to change, with its conversation locked.</summary>
    private async Task<(Conversation Conversation, Message Message)> FindOwnMessageAsync(Guid userId, Guid conversationId, Guid messageId, CancellationToken cancellationToken)
    {
        var conversation = await repository.FindConversationAsync(conversationId, true, cancellationToken).ConfigureAwait(false);
        if (conversation is null || !conversation.Involves(userId))
        {
            throw new MessagingDomainException("messaging.not_found", "Conversation not found.");
        }

        var message = await repository.FindMessageAsync(conversationId, messageId, forUpdate: true, cancellationToken).ConfigureAwait(false);
        return message is null || message.IsHiddenFor(userId)
            ? throw new MessagingDomainException("messaging.message_not_found", "Message not found.")
            : (conversation, message);
    }

    /// <summary>The caller's conversations, newest message first; the pinned ones come before the others on the first page.</summary>
    public async Task<ConversationPage> ListAsync(Guid userId, string? cursor, CancellationToken cancellationToken)
    {
        var (beforeAt, beforeId) = ParseCursor(cursor);
        var size = options.ConversationPageSize;
        var page = await repository.ListConversationsAsync(userId, beforeAt, beforeId, size + 1, cancellationToken).ConfigureAwait(false);
        var items = page.Take(size).ToList();
        var pinned = cursor is null ? await repository.ListPinnedAsync(userId, cancellationToken).ConfigureAwait(false) : [];
        List<Conversation> shown = [.. pinned, .. items.ExceptBy(pinned.Select(p => p.Id), c => c.Id)];
        var last = await repository.LastMessagesAsync(userId, [.. shown.Select(c => c.Id)], cancellationToken).ConfigureAwait(false);
        var views = shown.Select(c => View(c, userId, last.GetValueOrDefault(c.Id), canSend: null)).ToList();
        var next = page.Count > size ? Cursor(items[^1].LastMessageAt, items[^1].Id) : null;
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
        var messages = await repository.MessagesAsync(userId, conversationId, beforeSeq, size + 1, cancellationToken).ConfigureAwait(false);
        var items = messages.Take(size).ToList();
        var quoted = await repository.MessagesAtAsync(conversationId, [.. items.Select(m => m.ReplyToSeq).OfType<long>().Distinct()], cancellationToken).ConfigureAwait(false);
        var canSend = await CanSendAsync(userId, conversation, cancellationToken).ConfigureAwait(false);
        var newest = beforeSeq is null ? items.FirstOrDefault() : null;
        return new MessagePage(
            View(conversation, userId, newest, canSend),
            [.. items.Select(m => MessageView.From(m, userId, m.ReplyToSeq is { } seq ? quoted.GetValueOrDefault(seq) : null, options))],
            messages.Count > size ? items[^1].Seq : null);
    }

    /// <summary>
    /// The newest message to the person that they have not read, for their phone's notification; null when there is none,
    /// it was deleted, or one of the two blocked the other since.
    /// </summary>
    public async Task<string?> NewestUnreadAsync(Guid userId, Guid conversationId, CancellationToken cancellationToken)
    {
        var conversation = await repository.FindConversationAsync(conversationId, false, cancellationToken).ConfigureAwait(false);
        if (conversation is null || !conversation.Involves(userId) || conversation.UnreadFor(userId) <= 0
            || await blocks.IsBlockedEitherWayAsync(userId, conversation.OtherThan(userId), cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        var read = conversation.ReadSeqOf(userId);
        var latest = await repository.MessagesAsync(userId, conversationId, null, options.MessagePageSize, cancellationToken).ConfigureAwait(false);
        return latest.FirstOrDefault(m => m.Seq > read && m.SenderId != userId && !m.IsDeleted)?.CurrentBody;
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

    /// <summary>Keeps a conversation at the top of the caller's list (a few at most), or no longer. Only the caller sees it.</summary>
    public Task PinAsync(Guid userId, Guid conversationId, bool pinned, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            await repository.LockUserAsync(userId, ct).ConfigureAwait(false); // the limit cannot be raced
            var conversation = await repository.FindConversationAsync(conversationId, true, ct).ConfigureAwait(false);
            if (conversation is null || !conversation.Involves(userId))
            {
                throw new MessagingDomainException("messaging.not_found", "Conversation not found.");
            }

            if (!pinned)
            {
                conversation.Unpin(userId);
            }
            else if (!conversation.IsPinnedFor(userId))
            {
                if ((await repository.ListPinnedAsync(userId, ct).ConfigureAwait(false)).Count >= options.MaxPinnedConversations)
                {
                    throw new MessagingDomainException("messaging.pin_limit", $"You can pin at most {options.MaxPinnedConversations} conversations.");
                }

                conversation.Pin(userId, clock.GetUtcNow());
            }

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
                var message = await repository.FindMessageAsync(conversationId, id, forUpdate: false, ct).ConfigureAwait(false);
                if (message is null || message.SenderId != other)
                {
                    return null;
                }

                evidence = Evidence(message, (await repository.EditsAsync([id], ct).ConfigureAwait(false))[id]);
            }
            else
            {
                var latest = await repository.LatestFromAsync(conversationId, other, options.ReportEvidenceMessages, ct).ConfigureAwait(false);
                var edits = await repository.EditsAsync([.. latest.Select(m => m.Id)], ct).ConfigureAwait(false);
                evidence = latest.Count == 0 ? null : string.Join("\n---\n", latest.OrderBy(m => m.Seq).Select(m => Evidence(m, edits[m.Id])));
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

    private async Task<(ConversationView Conversation, MessageView Message)> SendAsync(Guid userId, Guid conversationId, MessageText text, Guid? replyToId, CancellationToken cancellationToken)
    {
        await EnsureActiveAsync(userId, cancellationToken).ConfigureAwait(false);
        var current = await repository.FindConversationAsync(conversationId, false, cancellationToken).ConfigureAwait(false);
        if (current is null || !current.Involves(userId))
        {
            throw new MessagingDomainException("messaging.not_found", "Conversation not found.");
        }

        var otherId = current.OtherThan(userId);
        var (conversation, message, replyTo) = await unitOfWork.ExecuteAsync(async ct =>
        {
            var locked = await repository.FindConversationAsync(conversationId, true, ct).ConfigureAwait(false)
                ?? throw new MessagingDomainException("messaging.not_found", "Conversation not found.");

            // Checked after the lock, so a block or account closure that commits first always stops the message.
            await EnsureReachableAsync(userId, otherId, ct).ConfigureAwait(false);

            Message? answered = null;
            if (replyToId is { } id)
            {
                answered = await repository.FindMessageAsync(conversationId, id, forUpdate: false, ct).ConfigureAwait(false)
                    ?? throw new MessagingDomainException("messaging.message_not_found", "The message you answer is not here any more.");
                EnsureNotDeleted(answered);
            }

            var now = clock.GetUtcNow();
            var (added, notify) = locked.Append(Guid.CreateVersion7(now), userId, text, now, NotifyAgainAfter, answered);
            repository.AddMessage(added);
            if (notify)
            {
                repository.AddOutbox(MessagingEvents.MessageReceived(locked, otherId, now));
            }

            return (locked, added, answered);
        }, cancellationToken).ConfigureAwait(false);

        await live.MessageAsync(userId, otherId, message, replyTo, cancellationToken).ConfigureAwait(false);
        return (View(conversation, userId, message, canSend: true), MessageView.From(message, userId, replyTo, options));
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
        return new ConversationView(
            c.Id,
            c.SubjectKind,
            c.SubjectId,
            Role(c, viewerId),
            c.TitleEn,
            c.TitleMy,
            c.LastMessageAt,
            last is null || last.IsDeleted ? null : MessageView.Beginning(last.CurrentBody, options.PreviewLength),
            last is not null && last.SenderId == viewerId,
            last is { IsDeleted: true },
            c.UnreadFor(viewerId),
            c.LastSeq,
            c.ReadSeqOf(c.OtherThan(viewerId)),
            c.IsPinnedFor(viewerId),
            canSend);
    }

    private static string Role(Conversation c, Guid viewerId) => viewerId == c.StarterId ? "starter" : "owner";

    private static string Cursor(DateTimeOffset at, Guid id) => string.Create(CultureInfo.InvariantCulture, $"{at.UtcTicks}_{id:N}");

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
