using System.ComponentModel.DataAnnotations;
using ShweEain.Messaging.Domain;

namespace ShweEain.Messaging.Application;

/// <summary>Messaging settings (section <c>Messaging</c>, ADR-0017).</summary>
public sealed class MessagingOptions
{
    public const string SectionName = "Messaging";

    [Range(100, 10_000)] public int MaxMessageLength { get; set; } = 2000;

    /// <summary>New conversations a person may start in a rolling day (spam limit, FR-MSG-02).</summary>
    [Range(1, 1000)] public int NewConversationsPerDay { get; set; } = 20;

    /// <summary>Different listings whose contact channels a person may reveal in a rolling day (FR-MSG-03).</summary>
    [Range(1, 1000)] public int ContactRevealsPerDay { get; set; } = 20;

    /// <summary>Minutes after a notification until a new message in the still unread conversation notifies again.</summary>
    [Range(1, 1440)] public int NotifyAgainAfterMinutes { get; set; } = 15;

    /// <summary>Minutes after sending in which a person can edit their message.</summary>
    [Range(0, 1440)] public int EditMinutes { get; set; } = 15;

    /// <summary>How often one message can be edited (every version is kept for reports).</summary>
    [Range(0, 100)] public int MaxEditsPerMessage { get; set; } = 10;

    [Range(1, 100)] public int ConversationPageSize { get; set; } = 30;

    /// <summary>Conversations a person can keep at the top of their list; all of them are on its first page.</summary>
    [Range(1, 50)] public int MaxPinnedConversations { get; set; } = 5;

    [Range(1, 200)] public int MessagePageSize { get; set; } = 50;

    [Range(1, 100)] public int StarredPageSize { get; set; } = 30;

    /// <summary>How many of the reported person's latest messages a report copies when no message is named.</summary>
    [Range(1, 50)] public int ReportEvidenceMessages { get; set; } = 5;

    /// <summary>Reports a person can make in a day (reporting the same message or conversation again adds nothing).</summary>
    [Range(1, 1000)] public int ReportsPerDay { get; set; } = 10;

    /// <summary>Hub connections one person may hold at once (phones, tablets, reconnects); more are refused.</summary>
    [Range(1, 100)] public int MaxHubConnectionsPerUser { get; set; } = 5;

    /// <summary>Hub connections a person may open per minute.</summary>
    [Range(1, 1000)] public int HubConnectsPerMinute { get; set; } = 10;

    /// <summary>Length of the last-message preview in the conversation list.</summary>
    [Range(20, 500)] public int PreviewLength { get; set; } = 120;

    /// <summary>Per-user request limits (per minute) of the API: reads, sent messages, other writes, contact reveals.</summary>
    [Range(1, 10_000)] public int ReadsPerMinute { get; set; } = 120;

    [Range(1, 1000)] public int MessagesPerMinute { get; set; } = 20;

    [Range(1, 1000)] public int WritesPerMinute { get; set; } = 60;

    [Range(1, 1000)] public int RevealsPerMinute { get; set; } = 10;

    /// <summary>Largest SignalR frame the server accepts from an app (it sends only pings and the handshake).</summary>
    [Range(1024, 65_536)] public int HubMaxReceiveBytes { get; set; } = 4096;
}

/// <summary>A listing someone may start a conversation about: live, with its advertiser and the channels it offers.</summary>
public sealed record ListingSubject(Guid AdvertiserId, bool OffersChat, IReadOnlySet<string> ContactKinds, string? TitleEn, string? TitleMy);

/// <summary>An active Room Wanted request someone may start a conversation about.</summary>
public sealed record RequestSubject(Guid OwnerId, bool OffersChat);

/// <summary>A contact channel the advertiser verified and agreed to show on listings (Profile, Phase 12).</summary>
public sealed record ShownContact(string Kind, string Value);

public interface IMessagingSubjects
{
    /// <summary>The live listing; null when it does not exist or is not live.</summary>
    Task<ListingSubject?> FindLiveListingAsync(Guid listingId, CancellationToken cancellationToken);

    /// <summary>The active request; null when it does not exist or is not active.</summary>
    Task<RequestSubject?> FindActiveRequestAsync(Guid requestId, CancellationToken cancellationToken);
}

/// <summary>Knows offensive words (adapter in Core.Api, shared with ads and requests).</summary>
public interface IMessagingTextScreen
{
    bool IsOffensive(params string?[] texts);
}

public interface IMessagingBlocks
{
    /// <summary>True when either person has blocked the other (Profile blocks).</summary>
    Task<bool> IsBlockedEitherWayAsync(Guid userId, Guid otherId, CancellationToken cancellationToken);

    /// <summary>Blocks <paramref name="otherId"/> for <paramref name="userId"/> (idempotent).</summary>
    Task BlockAsync(Guid userId, Guid otherId, Guid? sourceListingId, CancellationToken cancellationToken);
}

public interface IMessagingMembers
{
    /// <summary>True while the account's deletion is pending, and after it is deleted.</summary>
    Task<bool> IsClosingAccountAsync(Guid userId, CancellationToken cancellationToken);
}

public interface IMessagingContacts
{
    Task<IReadOnlyList<ShownContact>> ShownContactsAsync(Guid advertiserId, CancellationToken cancellationToken);
}

/// <summary>Pushes changes to connected apps (the SignalR hub); called after the change is committed.</summary>
public interface IMessagingLiveNotifier
{
    /// <summary>A new message, with the one it answers, to both participants (each sees it from their side). Never throws.</summary>
    Task MessageAsync(Guid senderId, Guid recipientId, Message message, Message? replyTo, CancellationToken cancellationToken);

    /// <summary>A reaction was set or removed; to both participants. Never throws.</summary>
    Task ReactionAsync(Guid userId, Guid otherId, Message message, CancellationToken cancellationToken);

    /// <summary>The sender edited a message or deleted it for everyone; to both participants. Never throws.</summary>
    Task ChangedAsync(Guid senderId, Guid recipientId, Message message, Message? replyTo, CancellationToken cancellationToken);

    /// <summary>The person deleted a message for themselves; to their own apps only. Never throws.</summary>
    Task HiddenAsync(Guid userId, Guid conversationId, Guid messageId, CancellationToken cancellationToken);

    /// <summary>The other participant has read <paramref name="conversationId"/> up to <paramref name="seq"/>. Never throws.</summary>
    Task ReadAsync(Guid recipientId, Guid conversationId, long seq, CancellationToken cancellationToken);
}

/// <summary>A stored report with its evidence, for moderators (Phase 20). The reporter is null once their account is deleted.</summary>
public sealed record ReportRecord(
    Guid Id,
    Guid ConversationId,
    Guid? ReporterId,
    Guid ReportedUserId,
    Guid? MessageId,
    ReportReason Reason,
    string? Details,
    string? Evidence,
    DateTimeOffset CreatedAt,
    SubjectKind? SubjectKind,
    Guid? SubjectId,
    string? TitleEn,
    string? TitleMy);

/// <summary>An integration event row for <c>messaging.outbox</c> (ADR-0005, ADR-0017).</summary>
public sealed record MessagingOutboxMessage(
    Guid Id,
    string EventType,
    int EventVersion,
    Guid AggregateId,
    long AggregateVersion,
    string Priority,
    string Payload,
    DateTimeOffset OccurredAt);

/// <summary>Retention of schema <c>messaging</c> (Core.Api's retention job). Each call is its own transaction.</summary>
public interface IMessagingRetention
{
    /// <summary>Erases up to <paramref name="limit"/> conversations, with their messages, whose last message is older.</summary>
    Task<int> EraseConversationsIdleSinceAsync(DateTimeOffset before, int limit, CancellationToken cancellationToken);

    Task<int> EraseRevealsBeforeAsync(DateTimeOffset before, CancellationToken cancellationToken);

    /// <summary>Erases reports with the message text they copied (their moderation case is being erased).</summary>
    Task<int> EraseReportsAsync(IReadOnlyCollection<Guid> reportIds, CancellationToken cancellationToken);
}

public interface IMessagingRepository
{
    Task<Conversation?> FindConversationAsync(Guid id, bool lockForUpdate, CancellationToken cancellationToken);

    Task<Conversation?> FindBySubjectAsync(SubjectKind kind, Guid subjectId, Guid starterId, CancellationToken cancellationToken);

    /// <summary>The user's pinned conversations, newest message first.</summary>
    Task<IReadOnlyList<Conversation>> ListPinnedAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>The user's visible conversations without the pinned ones, newest message first, before the cursor.</summary>
    Task<IReadOnlyList<Conversation>> ListConversationsAsync(Guid userId, DateTimeOffset? beforeAt, Guid? beforeId, int limit, CancellationToken cancellationToken);

    /// <summary>The user's conversations with any of <paramref name="otherIds"/>, hidden ones too, newest message first.</summary>
    Task<IReadOnlyList<Conversation>> ListConversationsWithAsync(Guid userId, IReadOnlyCollection<Guid> otherIds, CancellationToken cancellationToken);

    /// <summary>The last message of each conversation that the viewer has not deleted for themselves.</summary>
    Task<IReadOnlyDictionary<Guid, Message>> LastMessagesAsync(Guid viewerId, IReadOnlyCollection<Guid> conversationIds, CancellationToken cancellationToken);

    /// <summary>Messages before <paramref name="beforeSeq"/>, newest first, without those the viewer deleted for themselves.</summary>
    Task<IReadOnlyList<Message>> MessagesAsync(Guid viewerId, Guid conversationId, long? beforeSeq, int limit, CancellationToken cancellationToken);

    /// <summary>The messages the user marked with a star, latest star first, before the cursor.</summary>
    Task<IReadOnlyList<StarredRecord>> StarredAsync(Guid userId, DateTimeOffset? beforeAt, Guid? beforeId, int limit, CancellationToken cancellationToken);

    /// <summary>Messages by their position, also those someone deleted for themselves (for quotes).</summary>
    Task<IReadOnlyDictionary<long, Message>> MessagesAtAsync(Guid conversationId, IReadOnlyCollection<long> seqs, CancellationToken cancellationToken);

    /// <summary>The message; changes to it are saved when <paramref name="forUpdate"/> (lock the conversation first).</summary>
    Task<Message?> FindMessageAsync(Guid conversationId, Guid messageId, bool forUpdate, CancellationToken cancellationToken);

    Task<IReadOnlyList<Message>> LatestFromAsync(Guid conversationId, Guid senderId, int limit, CancellationToken cancellationToken);

    Task<int> CountStartedSinceAsync(Guid starterId, DateTimeOffset since, CancellationToken cancellationToken);

    Task<long> UnreadTotalAsync(Guid userId, CancellationToken cancellationToken);

    Task<ContactReveal?> FindRevealAsync(Guid userId, Guid listingId, CancellationToken cancellationToken);

    Task<int> CountRevealsSinceAsync(Guid userId, DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>Whether the reporter already reported this conversation (with no message) or this message.</summary>
    Task<bool> HasReportAsync(Guid reporterId, Guid conversationId, Guid? messageId, CancellationToken cancellationToken);

    Task<int> CountReportsSinceAsync(Guid reporterId, DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>Reports by ID (at most a few hundred) with the subject and title of their conversation, if it still exists.</summary>
    Task<IReadOnlyList<ReportRecord>> FindReportsAsync(IReadOnlyCollection<Guid> reportIds, CancellationToken cancellationToken);

    /// <summary>Serialises a person's starts and reveals, so the daily limits cannot be raced.</summary>
    Task LockUserAsync(Guid userId, CancellationToken cancellationToken);

    void AddConversation(Conversation conversation);

    void AddMessage(Message message);

    void AddEdit(MessageEdit edit);

    /// <summary>Every edit of the messages, oldest first, by message ID (evidence for reports).</summary>
    Task<ILookup<Guid, MessageEdit>> EditsAsync(IReadOnlyCollection<Guid> messageIds, CancellationToken cancellationToken);

    void AddReport(ConversationReport report);

    void AddReveal(ContactReveal reveal);

    void AddOutbox(MessagingOutboxMessage message);

    /// <summary>Account deletion: every conversation the person is in (with its messages), their reveals and their reports.</summary>
    Task RemoveAllOfAsync(Guid userId, CancellationToken cancellationToken);
}

/// <summary>A message with a star and its conversation.</summary>
public sealed record StarredRecord(Conversation Conversation, Message Message);

public interface IMessagingUnitOfWork
{
    /// <summary>Runs <paramref name="work"/> in one transaction and saves the tracked changes.</summary>
    Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken);
}

/// <summary>
/// The message another one answers; <see cref="Body"/> is its beginning, or null when the viewer deleted it for themselves
/// or (<see cref="Deleted"/>) its sender for everyone.
/// </summary>
public sealed record QuoteView(Guid Id, bool Mine, string? Body, bool Deleted);

/// <summary>
/// A message as one participant sees it, with both participants' reactions. When its sender deleted it for everyone, the
/// text is empty and there are no reactions or quote. <see cref="EditableUntil"/> is set for the viewer's own messages;
/// <see cref="Starred"/> is the viewer's own star.
/// </summary>
public sealed record MessageView(
    Guid Id,
    Guid ConversationId,
    long Seq,
    bool Mine,
    string Body,
    DateTimeOffset SentAt,
    QuoteView? ReplyTo,
    MessageReaction? MyReaction,
    MessageReaction? OtherReaction,
    bool Edited,
    bool Deleted,
    DateTimeOffset? EditableUntil,
    bool Starred)
{
    /// <summary>Length of the quoted text.</summary>
    public const int QuoteLength = 120;

    public static MessageView From(Message message, Guid viewerId, Message? replyTo, MessagingOptions options)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(options);
        var mine = message.SenderId == viewerId;
        if (message.IsDeleted)
        {
            return new MessageView(message.Id, message.ConversationId, message.Seq, mine, string.Empty, message.SentAt, null, null, null, Edited: false, Deleted: true, null, Starred: false);
        }

        return new MessageView(
            message.Id,
            message.ConversationId,
            message.Seq,
            mine,
            message.CurrentBody,
            message.SentAt,
            replyTo is null ? null : Quote(replyTo, viewerId),
            message.ReactionOf(viewerId),
            message.ReactionOfOtherThan(viewerId),
            Edited: message.EditedAt is not null,
            Deleted: false,
            mine ? message.EditableUntil(TimeSpan.FromMinutes(options.EditMinutes), options.MaxEditsPerMessage) : null,
            message.StarredAtOf(viewerId) is not null);
    }

    private static QuoteView Quote(Message quoted, Guid viewerId) =>
        new(quoted.Id, quoted.SenderId == viewerId, quoted.IsHiddenFor(viewerId) || quoted.IsDeleted ? null : Beginning(quoted.CurrentBody, QuoteLength), quoted.IsDeleted);

    /// <summary>At most <paramref name="length"/> characters, never half an emoji.</summary>
    public static string Beginning(string text, int length)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length <= length)
        {
            return text;
        }

        return text[..(char.IsHighSurrogate(text[length - 1]) ? length - 1 : length)];
    }
}

/// <summary>
/// A conversation as one participant sees it. <see cref="Role"/> is the caller's role: <c>starter</c> or
/// <c>owner</c> (the advertiser or the request's poster). The other person's ID is never shown. <see cref="CanSend"/>
/// is checked only when one conversation is opened (null in the list).
/// </summary>
public sealed record ConversationView(
    Guid Id,
    SubjectKind SubjectKind,
    Guid SubjectId,
    string Role,
    string? TitleEn,
    string? TitleMy,
    DateTimeOffset LastMessageAt,
    string? LastMessage,
    bool LastMessageMine,
    bool LastMessageDeleted,
    long Unread,
    long LastSeq,
    long OtherReadSeq,
    bool Pinned,
    bool? CanSend);

/// <summary>A message with the viewer's star, with what its conversation is about; without the message it answers.</summary>
public sealed record StarredView(SubjectKind SubjectKind, string Role, string? TitleEn, string? TitleMy, MessageView Message);

public sealed record StarredPage(IReadOnlyList<StarredView> Items, string? NextCursor);

public sealed record ConversationPage(IReadOnlyList<ConversationView> Items, string? NextCursor);

public sealed record MessagePage(ConversationView Conversation, IReadOnlyList<MessageView> Items, long? NextBeforeSeq);

public sealed record StartResult(ConversationView Conversation, MessageView Message, bool Created);

public sealed record ContactRevealResult(IReadOnlyList<ShownContact> Channels);
