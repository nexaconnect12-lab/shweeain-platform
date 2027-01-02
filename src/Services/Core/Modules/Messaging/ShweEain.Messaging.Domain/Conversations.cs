using System.Globalization;
using System.Text;

namespace ShweEain.Messaging.Domain;

/// <summary>What a conversation is about (ADR-0017).</summary>
public enum SubjectKind
{
    Listing,
    WantedRequest,
}

/// <summary>Why a participant reported a conversation or a message (FR-MSG-02).</summary>
public enum ReportReason
{
    Spam,
    Scam,
    Harassment,

    /// <summary>Danger to a person, or a threat.</summary>
    Danger,
    Other,
}

/// <summary>A participant's answer to a message with one emoji; a fixed set, so it cannot carry text.</summary>
public enum MessageReaction
{
    Like,
    Love,
    Laugh,
    Wow,
    Sad,
    Thanks,
}

public sealed class MessagingDomainException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

/// <summary>
/// A conversation between the person who started it and the owner of its subject (a listing's advertiser or a request's
/// poster). One per subject and starter. Each side has a read position (the last message sequence it has seen), a
/// notified position and time (the message and moment of the last push it was sent, so a burst gives one push) and a
/// hidden time.
/// </summary>
public sealed class Conversation
{
    public const int MaxTitleLength = 200;

    private Conversation()
    {
    }

    public Guid Id { get; private set; }

    public SubjectKind SubjectKind { get; private set; }

    public Guid SubjectId { get; private set; }

    public Guid StarterId { get; private set; }

    public Guid OwnerId { get; private set; }

    /// <summary>The listing title when the conversation started (for the list); null for requests.</summary>
    public string? TitleEn { get; private set; }

    public string? TitleMy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset LastMessageAt { get; private set; }

    public long LastSeq { get; private set; }

    public long StarterReadSeq { get; private set; }

    public long OwnerReadSeq { get; private set; }

    public long StarterNotifiedSeq { get; private set; }

    public long OwnerNotifiedSeq { get; private set; }

    /// <summary>When the starter was last notified; null when never, or before this was kept.</summary>
    public DateTimeOffset? StarterNotifiedAt { get; private set; }

    public DateTimeOffset? OwnerNotifiedAt { get; private set; }

    public DateTimeOffset? StarterHiddenAt { get; private set; }

    public DateTimeOffset? OwnerHiddenAt { get; private set; }

    /// <summary>When the starter pinned it to the top of their own list; the other person is never told.</summary>
    public DateTimeOffset? StarterPinnedAt { get; private set; }

    public DateTimeOffset? OwnerPinnedAt { get; private set; }

    public static Conversation Start(Guid id, SubjectKind kind, Guid subjectId, Guid starterId, Guid ownerId, string? titleEn, string? titleMy, DateTimeOffset now)
    {
        if (id == Guid.Empty || subjectId == Guid.Empty || starterId == Guid.Empty || ownerId == Guid.Empty)
        {
            throw new MessagingDomainException("messaging.invalid", "Conversation, subject and participant IDs are required.");
        }

        if (starterId == ownerId)
        {
            throw new MessagingDomainException("messaging.own_subject", "You cannot start a conversation about your own ad.");
        }

        return new Conversation
        {
            Id = id,
            SubjectKind = kind,
            SubjectId = subjectId,
            StarterId = starterId,
            OwnerId = ownerId,
            TitleEn = Clip(titleEn),
            TitleMy = Clip(titleMy),
            CreatedAt = now,
            LastMessageAt = now,
        };
    }

    public bool Involves(Guid userId) => userId == StarterId || userId == OwnerId;

    public Guid OtherThan(Guid userId) => userId == StarterId ? OwnerId : StarterId;

    public long ReadSeqOf(Guid userId) => userId == StarterId ? StarterReadSeq : OwnerReadSeq;

    public long UnreadFor(Guid userId) => LastSeq - ReadSeqOf(userId);

    public bool IsHiddenFor(Guid userId) => (userId == StarterId ? StarterHiddenAt : OwnerHiddenAt) is not null;

    public bool IsPinnedFor(Guid userId) => (userId == StarterId ? StarterPinnedAt : OwnerPinnedAt) is not null;

    /// <summary>Keeps the conversation at the top of the user's list, also one they had removed from it.</summary>
    public void Pin(Guid userId, DateTimeOffset now)
    {
        if (userId == StarterId)
        {
            StarterPinnedAt ??= now;
            StarterHiddenAt = null;
        }
        else if (userId == OwnerId)
        {
            OwnerPinnedAt ??= now;
            OwnerHiddenAt = null;
        }
    }

    public void Unpin(Guid userId)
    {
        if (userId == StarterId)
        {
            StarterPinnedAt = null;
        }
        else if (userId == OwnerId)
        {
            OwnerPinnedAt = null;
        }
    }

    /// <summary>
    /// Adds a message from <paramref name="senderId"/>: the sender has read everything, both sides see the conversation
    /// again. Returns the message and whether the recipient should be notified: for their first unread message since they
    /// last read the conversation, and again when the last notification is at least <paramref name="notifyAgainAfter"/>
    /// old, so one missed notification does not silence the conversation. <paramref name="replyTo"/> is the message it answers.
    /// </summary>
    public (Message Message, bool Notify) Append(Guid messageId, Guid senderId, MessageText text, DateTimeOffset now, TimeSpan notifyAgainAfter, Message? replyTo = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!Involves(senderId))
        {
            throw new MessagingDomainException("messaging.not_participant", "Only the two participants can write here.");
        }

        if (replyTo is not null && (replyTo.ConversationId != Id || replyTo.IsHiddenFor(senderId)))
        {
            throw new MessagingDomainException("messaging.message_not_found", "The message you answer is not here any more.");
        }

        LastSeq++;
        LastMessageAt = now;
        StarterHiddenAt = null;
        OwnerHiddenAt = null;
        bool notify;
        if (senderId == StarterId)
        {
            StarterReadSeq = LastSeq;
            notify = OwnerReadSeq >= OwnerNotifiedSeq || IsDue(OwnerNotifiedAt);
            if (notify)
            {
                OwnerNotifiedSeq = LastSeq;
                OwnerNotifiedAt = now;
            }
        }
        else
        {
            OwnerReadSeq = LastSeq;
            notify = StarterReadSeq >= StarterNotifiedSeq || IsDue(StarterNotifiedAt);
            if (notify)
            {
                StarterNotifiedSeq = LastSeq;
                StarterNotifiedAt = now;
            }
        }

        return (Message.Create(messageId, Id, LastSeq, senderId, text, replyTo?.Seq, now), notify);

        bool IsDue(DateTimeOffset? notifiedAt) => notifiedAt is null || now - notifiedAt >= notifyAgainAfter;
    }

    /// <summary>Marks messages up to <paramref name="seq"/> read for the user (never backwards); true when it moved.</summary>
    public bool MarkRead(Guid userId, long seq)
    {
        var target = Math.Clamp(seq, 0, LastSeq);
        if (userId == StarterId && target > StarterReadSeq)
        {
            StarterReadSeq = target;
            return true;
        }

        if (userId == OwnerId && target > OwnerReadSeq)
        {
            OwnerReadSeq = target;
            return true;
        }

        return false;
    }

    /// <summary>Hides the conversation from the user's list until a new message arrives (history is kept); it counts as read and is no longer pinned.</summary>
    public void Hide(Guid userId, DateTimeOffset now)
    {
        MarkRead(userId, LastSeq);
        Unpin(userId);
        if (userId == StarterId)
        {
            StarterHiddenAt ??= now;
        }
        else if (userId == OwnerId)
        {
            OwnerHiddenAt ??= now;
        }
    }

    private static string? Clip(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= MaxTitleLength ? trimmed : trimmed[..MaxTitleLength];
    }
}

/// <summary>
/// One message. What each participant did with it (a reaction, "delete for me") is kept for the sender and the recipient
/// separately; deleting it for oneself changes nothing for the other person.
/// </summary>
public sealed class Message
{
    private Message()
    {
        Body = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid ConversationId { get; private set; }

    public long Seq { get; private set; }

    public Guid SenderId { get; private set; }

    public string Body { get; private set; }

    public DateTimeOffset SentAt { get; private set; }

    /// <summary>The message of the same conversation that this one answers.</summary>
    public long? ReplyToSeq { get; private set; }

    public MessageReaction? SenderReaction { get; private set; }

    public MessageReaction? RecipientReaction { get; private set; }

    public bool HiddenForSender { get; private set; }

    public bool HiddenForRecipient { get; private set; }

    /// <summary>When the sender marked it with a star, to find it again; the other person is never told.</summary>
    public DateTimeOffset? SenderStarredAt { get; private set; }

    public DateTimeOffset? RecipientStarredAt { get; private set; }

    /// <summary>The text after the last edit; <see cref="Body"/> always stays what was sent first (evidence for reports).</summary>
    public string? EditedBody { get; private set; }

    public DateTimeOffset? EditedAt { get; private set; }

    public int EditCount { get; private set; }

    /// <summary>When the sender deleted it for everyone: both participants see only that there was a message.</summary>
    public DateTimeOffset? DeletedAt { get; private set; }

    public bool IsDeleted => DeletedAt is not null;

    /// <summary>What the participants see (unless it is deleted).</summary>
    public string CurrentBody => EditedBody ?? Body;

    /// <summary>Until when its sender can edit it; null when that is over for another reason than time.</summary>
    public DateTimeOffset? EditableUntil(TimeSpan editTime, int maxEdits) => IsDeleted || EditCount >= maxEdits ? null : SentAt + editTime;

    /// <summary>Replaces the text the participants see; the returned version is to be stored. Null when nothing changed.</summary>
    public MessageEdit? Edit(MessageText text, DateTimeOffset now, TimeSpan editTime, int maxEdits)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (EditableUntil(editTime, maxEdits) is not { } until || now > until)
        {
            throw new MessagingDomainException("messaging.edit_closed", "The message can no longer be edited.");
        }

        if (text.Value == CurrentBody)
        {
            return null;
        }

        EditedBody = text.Value;
        EditedAt = now;
        EditCount++;
        return MessageEdit.Create(Id, EditCount, text, now);
    }

    /// <summary>"Delete for everyone"; true when it was not deleted before.</summary>
    public bool Delete(DateTimeOffset now)
    {
        if (IsDeleted)
        {
            return false;
        }

        DeletedAt = now;
        SenderStarredAt = null;
        RecipientStarredAt = null;
        return true;
    }

    public bool IsHiddenFor(Guid userId) => userId == SenderId ? HiddenForSender : HiddenForRecipient;

    public DateTimeOffset? StarredAtOf(Guid userId) => userId == SenderId ? SenderStarredAt : RecipientStarredAt;

    /// <summary>Marks the message with the participant's star; an existing star keeps its time.</summary>
    public void Star(Guid userId, DateTimeOffset now) => SetStar(userId, StarredAtOf(userId) ?? now);

    public void Unstar(Guid userId) => SetStar(userId, null);

    private void SetStar(Guid userId, DateTimeOffset? at)
    {
        if (userId == SenderId)
        {
            SenderStarredAt = at;
        }
        else
        {
            RecipientStarredAt = at;
        }
    }

    public MessageReaction? ReactionOf(Guid userId) => userId == SenderId ? SenderReaction : RecipientReaction;

    public MessageReaction? ReactionOfOtherThan(Guid userId) => userId == SenderId ? RecipientReaction : SenderReaction;

    /// <summary>Sets, changes or (null) removes a participant's reaction; true when something changed.</summary>
    public bool React(Guid userId, MessageReaction? reaction)
    {
        if (ReactionOf(userId) == reaction)
        {
            return false;
        }

        if (userId == SenderId)
        {
            SenderReaction = reaction;
        }
        else
        {
            RecipientReaction = reaction;
        }

        return true;
    }

    /// <summary>"Delete for me": the participant no longer sees it, the other one still does.</summary>
    public void HideFor(Guid userId)
    {
        Unstar(userId);
        if (userId == SenderId)
        {
            HiddenForSender = true;
        }
        else
        {
            HiddenForRecipient = true;
        }
    }

    internal static Message Create(Guid id, Guid conversationId, long seq, Guid senderId, MessageText text, long? replyToSeq, DateTimeOffset now) =>
        new() { Id = id, ConversationId = conversationId, Seq = seq, SenderId = senderId, Body = text.Value, ReplyToSeq = replyToSeq, SentAt = now };
}

/// <summary>One edit of a message with its new text; never changed afterwards, so a report shows every version.</summary>
public sealed class MessageEdit
{
    private MessageEdit()
    {
        Body = string.Empty;
    }

    public Guid MessageId { get; private set; }

    /// <summary>1 for the first edit.</summary>
    public int Number { get; private set; }

    public string Body { get; private set; }

    public DateTimeOffset EditedAt { get; private set; }

    internal static MessageEdit Create(Guid messageId, int number, MessageText text, DateTimeOffset now) =>
        new() { MessageId = messageId, Number = number, Body = text.Value, EditedAt = now };
}

/// <summary>
/// The text of a message: trimmed, NFC-normalised, 1–<c>maxLength</c> characters, without control characters (line
/// feed and tab allowed) or invisible format characters (ZWNJ and ZWJ allowed: Myanmar text uses them), the same rule
/// as listing and request text (T-25, T-66).
/// </summary>
public sealed record MessageText
{
    private MessageText(string value) => Value = value;

    public string Value { get; }

    public static MessageText Create(string? value, int maxLength)
    {
        if (value is not null && HasLoneSurrogate(value))
        {
            throw new MessagingDomainException("messaging.message_invalid_characters", "The message contains characters that are not allowed.");
        }

        var text = string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim().Normalize(NormalizationForm.FormC);
        if (text.Length == 0)
        {
            throw new MessagingDomainException("messaging.message_empty", "Write a message first.");
        }

        if (text.Length > maxLength)
        {
            throw new MessagingDomainException("messaging.message_too_long", $"A message can be at most {maxLength} characters.");
        }

        if (text.EnumerateRunes().Any(IsForbidden))
        {
            throw new MessagingDomainException("messaging.message_invalid_characters", "The message contains characters that are not allowed.");
        }

        return new MessageText(text);
    }

    private static bool HasLoneSurrogate(string value)
    {
        for (var i = 0; i < value.Length; i++)
        {
            if (char.IsHighSurrogate(value[i]) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
            {
                i++;
            }
            else if (char.IsSurrogate(value[i]))
            {
                return true;
            }
        }

        return false;
    }

    // Whole code points, so invisible characters beyond U+FFFF (tag characters, shorthand format controls) are caught
    // too; unpaired surrogates, private-use and unassigned code points are refused.
    private static bool IsForbidden(Rune r) => Rune.GetUnicodeCategory(r) switch
    {
        UnicodeCategory.Control => r.Value is not '\n' and not '\t',
        UnicodeCategory.Format => r.Value is not 0x200C and not 0x200D,
        UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.Surrogate
            or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned => true,
        _ => false,
    };
}

/// <summary>A participant's report of a conversation or one of its messages; the reported text is copied as evidence.</summary>
public sealed class ConversationReport
{
    public const int MaxDetailsLength = 500;

    private ConversationReport()
    {
    }

    public Guid Id { get; private set; }

    public Guid ConversationId { get; private set; }

    /// <summary>Null once the reporter's account is deleted; the report stays as evidence for its case (ADR-0019).</summary>
    public Guid? ReporterId { get; private set; }

    public Guid ReportedUserId { get; private set; }

    public Guid? MessageId { get; private set; }

    public ReportReason Reason { get; private set; }

    public string? Details { get; private set; }

    /// <summary>What the conversation was about, copied because the report outlives it; it holds the ad while a case exists.</summary>
    public SubjectKind? SubjectKind { get; private set; }

    public Guid? SubjectId { get; private set; }

    public string? TitleEn { get; private set; }

    public string? TitleMy { get; private set; }

    /// <summary>The reported message's text, or the other person's latest messages, when the report was made.</summary>
    public string? Evidence { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static ConversationReport Create(Guid id, Conversation conversation, Guid reporterId, Guid? messageId, ReportReason reason, string? details, string? evidence, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        if (!conversation.Involves(reporterId))
        {
            throw new MessagingDomainException("messaging.not_participant", "Only a participant can report this conversation.");
        }

        string? cleaned;
        try
        {
            cleaned = string.IsNullOrWhiteSpace(details) ? null : MessageText.Create(details, MaxDetailsLength).Value;
        }
        catch (MessagingDomainException e)
        {
            throw new MessagingDomainException(e.Code.Replace("messaging.message_", "messaging.details_", StringComparison.Ordinal), $"Report details must be at most {MaxDetailsLength} characters, without hidden characters.");
        }
        return new ConversationReport
        {
            Id = id,
            ConversationId = conversation.Id,
            ReporterId = reporterId,
            ReportedUserId = conversation.OtherThan(reporterId),
            MessageId = messageId,
            Reason = reason,
            Details = cleaned,
            SubjectKind = conversation.SubjectKind,
            SubjectId = conversation.SubjectId,
            TitleEn = conversation.TitleEn,
            TitleMy = conversation.TitleMy,
            Evidence = evidence,
            CreatedAt = now,
        };
    }
}

/// <summary>A reveal of a listing's consented contact channels to one person (counted for the daily limit).</summary>
public sealed class ContactReveal
{
    private ContactReveal()
    {
    }

    public Guid UserId { get; private set; }

    public Guid ListingId { get; private set; }

    public Guid AdvertiserId { get; private set; }

    public DateTimeOffset RevealedAt { get; private set; }

    public static ContactReveal Create(Guid userId, Guid listingId, Guid advertiserId, DateTimeOffset now) =>
        new() { UserId = userId, ListingId = listingId, AdvertiserId = advertiserId, RevealedAt = now };

    public void Again(DateTimeOffset now) => RevealedAt = now;
}
