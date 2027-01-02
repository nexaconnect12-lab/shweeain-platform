/// What a conversation is about (ADR-0017).
enum SubjectKind {
  listing('listing'),
  wantedRequest('wanted_request');

  const SubjectKind(this.wire);

  final String wire;

  static SubjectKind? parse(Object? value) => switch (value) {
    'listing' => SubjectKind.listing,
    'wanted_request' => SubjectKind.wantedRequest,
    _ => null,
  };
}

/// Why a conversation or message is reported.
enum ReportReason {
  spam('spam'),
  scam('scam'),
  harassment('harassment'),
  danger('danger'),
  other('other');

  const ReportReason(this.wire);

  final String wire;
}

/// A conversation as the signed-in person sees it. The other person is never named: the app shows what the
/// conversation is about and whether the caller started it (a tenant or advertiser) or owns the ad.
class Conversation {
  const Conversation({
    required this.id,
    required this.subjectKind,
    required this.subjectId,
    required this.isStarter,
    required this.lastMessageAt,
    required this.unread,
    required this.lastSeq,
    required this.otherReadSeq,
    this.titleEn,
    this.titleMy,
    this.lastMessage,
    this.lastMessageMine = false,
    this.lastMessageDeleted = false,
    this.pinned = false,
    this.canSend,
  });

  final String id;
  final SubjectKind subjectKind;
  final String subjectId;

  /// True when the caller started it; false when it is about the caller's own listing or request.
  final bool isStarter;
  final String? titleEn;
  final String? titleMy;
  final DateTime lastMessageAt;
  final String? lastMessage;
  final bool lastMessageMine;

  /// The last message was deleted for everyone, so it has no text.
  final bool lastMessageDeleted;
  final int unread;
  final int lastSeq;

  /// The newest message the other person has read.
  final int otherReadSeq;

  /// The person keeps it at the top of their list; the other person does not know.
  final bool pinned;

  /// Whether the caller can write here now (null in the list: checked when the conversation is opened).
  final bool? canSend;

  String? title(String language) => language == 'my' ? (titleMy ?? titleEn) : (titleEn ?? titleMy);

  Conversation read() => copyWith(unread: 0);

  Conversation copyWith({
    int? unread,
    int? lastSeq,
    int? otherReadSeq,
    DateTime? lastMessageAt,
    String? lastMessage,
    bool? lastMessageMine,
    bool? lastMessageDeleted,
    bool? pinned,
    bool? canSend,
  }) => Conversation(
    id: id,
    subjectKind: subjectKind,
    subjectId: subjectId,
    isStarter: isStarter,
    titleEn: titleEn,
    titleMy: titleMy,
    lastMessageAt: lastMessageAt ?? this.lastMessageAt,
    lastMessage: lastMessage ?? this.lastMessage,
    lastMessageMine: lastMessageMine ?? this.lastMessageMine,
    lastMessageDeleted: lastMessageDeleted ?? this.lastMessageDeleted,
    unread: unread ?? this.unread,
    lastSeq: lastSeq ?? this.lastSeq,
    otherReadSeq: otherReadSeq ?? this.otherReadSeq,
    pinned: pinned ?? this.pinned,
    canSend: canSend ?? this.canSend,
  );

  /// Null when the conversation cannot be read (unknown subject, missing fields).
  static Conversation? fromJson(Object? json) {
    if (json is! Map) {
      return null;
    }

    final kind = SubjectKind.parse(json['subjectKind']);
    final id = json['id'];
    final subjectId = json['subjectId'];
    final at = DateTime.tryParse('${json['lastMessageAt']}');
    final unread = json['unread'];
    final lastSeq = json['lastSeq'];
    final otherReadSeq = json['otherReadSeq'];
    // Counts are never guessed: a conversation without them is not shown.
    if (kind == null ||
        id is! String ||
        subjectId is! String ||
        at == null ||
        unread is! num ||
        lastSeq is! num ||
        otherReadSeq is! num) {
      return null;
    }

    return Conversation(
      id: id,
      subjectKind: kind,
      subjectId: subjectId,
      isStarter: json['role'] == 'starter',
      titleEn: json['titleEn'] as String?,
      titleMy: json['titleMy'] as String?,
      lastMessageAt: at,
      lastMessage: json['lastMessage'] as String?,
      lastMessageMine: json['lastMessageMine'] == true,
      lastMessageDeleted: json['lastMessageDeleted'] == true,
      unread: unread.toInt(),
      lastSeq: lastSeq.toInt(),
      otherReadSeq: otherReadSeq.toInt(),
      pinned: json['pinned'] == true,
      canSend: json['canSend'] as bool?,
    );
  }
}

/// The emoji a message can be answered with; a fixed set, the same as the server's.
enum MessageReaction {
  like('👍'),
  love('❤️'),
  laugh('😂'),
  wow('😮'),
  sad('😢'),
  thanks('🙏');

  const MessageReaction(this.emoji);

  final String emoji;

  /// Null for none, and for one this version of the app does not know.
  static MessageReaction? parse(Object? value) => values.where((r) => r.name == value).firstOrNull;
}

/// The message another one answers: its beginning, or null when the person deleted it for themselves.
class QuotedMessage {
  const QuotedMessage({required this.id, required this.mine, this.body, this.deleted = false});

  final String? id;
  final bool mine;

  /// Null when the person deleted it for themselves, or its sender for everyone ([deleted]).
  final String? body;
  final bool deleted;

  static QuotedMessage? fromJson(Object? json) => json is Map
      ? QuotedMessage(
          id: json['id'] as String?,
          mine: json['mine'] == true,
          body: json['body'] as String?,
          deleted: json['deleted'] == true,
        )
      : null;
}

class ChatMessage {
  const ChatMessage({
    required this.id,
    required this.conversationId,
    required this.seq,
    required this.mine,
    required this.body,
    required this.sentAt,
    this.replyTo,
    this.myReaction,
    this.otherReaction,
    this.edited = false,
    this.deleted = false,
    this.editableUntil,
    this.starred = false,
  });

  final String id;
  final String conversationId;
  final int seq;
  final bool mine;
  final String body;
  final DateTime sentAt;
  final QuotedMessage? replyTo;
  final MessageReaction? myReaction;
  final MessageReaction? otherReaction;
  final bool edited;

  /// Its sender deleted it for everyone: there is no text any more.
  final bool deleted;

  /// Until when the person can edit it, by the server's clock and rules; null when they cannot.
  final DateTime? editableUntil;

  /// The person marked it, to find it again; the other person does not know.
  final bool starred;

  bool canEdit(DateTime now) => editableUntil?.isAfter(now) ?? false;

  ChatMessage withReactions({required MessageReaction? mine, required MessageReaction? other}) =>
      _with(replyTo: replyTo, myReaction: mine, otherReaction: other);

  ChatMessage withQuote(QuotedMessage quote) =>
      _with(replyTo: quote, myReaction: myReaction, otherReaction: otherReaction);

  ChatMessage withStar({required bool starred}) =>
      _with(replyTo: replyTo, myReaction: myReaction, otherReaction: otherReaction, starred: starred);

  ChatMessage _with({
    required QuotedMessage? replyTo,
    required MessageReaction? myReaction,
    required MessageReaction? otherReaction,
    bool? starred,
  }) => ChatMessage(
    id: id,
    conversationId: conversationId,
    seq: seq,
    mine: mine,
    body: body,
    sentAt: sentAt,
    replyTo: replyTo,
    myReaction: myReaction,
    otherReaction: otherReaction,
    edited: edited,
    deleted: deleted,
    editableUntil: editableUntil,
    starred: starred ?? this.starred,
  );

  /// What stays of it when its sender deletes it for everyone.
  ChatMessage asDeleted() => ChatMessage(
    id: id,
    conversationId: conversationId,
    seq: seq,
    mine: mine,
    body: '',
    sentAt: sentAt,
    deleted: true,
  );

  static ChatMessage? fromJson(Object? json) {
    if (json is! Map) {
      return null;
    }

    final id = json['id'];
    final conversationId = json['conversationId'];
    final seq = json['seq'];
    final body = json['body'];
    final at = DateTime.tryParse('${json['sentAt']}');
    if (id is! String || conversationId is! String || seq is! num || body is! String || at == null) {
      return null;
    }

    return ChatMessage(
      id: id,
      conversationId: conversationId,
      seq: seq.toInt(),
      mine: json['mine'] == true,
      body: body,
      sentAt: at,
      replyTo: QuotedMessage.fromJson(json['replyTo']),
      myReaction: MessageReaction.parse(json['myReaction']),
      otherReaction: MessageReaction.parse(json['otherReaction']),
      edited: json['edited'] == true,
      deleted: json['deleted'] == true,
      editableUntil: DateTime.tryParse('${json['editableUntil']}'),
      starred: json['starred'] == true,
    );
  }
}

class ConversationPage {
  const ConversationPage({required this.items, this.nextCursor});

  final List<Conversation> items;
  final String? nextCursor;
}

/// A message with the person's star and what its conversation is about.
class StarredMessage {
  const StarredMessage({
    required this.subjectKind,
    required this.isStarter,
    required this.message,
    this.titleEn,
    this.titleMy,
  });

  final SubjectKind subjectKind;
  final bool isStarter;
  final String? titleEn;
  final String? titleMy;
  final ChatMessage message;

  String? title(String language) => language == 'my' ? (titleMy ?? titleEn) : (titleEn ?? titleMy);

  static StarredMessage? fromJson(Object? json) {
    if (json is! Map) {
      return null;
    }

    final kind = SubjectKind.parse(json['subjectKind']);
    final message = ChatMessage.fromJson(json['message']);
    return kind == null || message == null
        ? null
        : StarredMessage(
            subjectKind: kind,
            isStarter: json['role'] == 'starter',
            titleEn: json['titleEn'] as String?,
            titleMy: json['titleMy'] as String?,
            message: message,
          );
  }
}

class StarredPage {
  const StarredPage({required this.items, this.nextCursor});

  final List<StarredMessage> items;
  final String? nextCursor;
}

/// Messages newest first.
class MessagePage {
  const MessagePage({required this.conversation, required this.items, this.nextBeforeSeq});

  final Conversation conversation;
  final List<ChatMessage> items;
  final int? nextBeforeSeq;
}

/// A sent message and the conversation it is in (created or continued).
class SentMessage {
  const SentMessage({required this.conversation, required this.message});

  final Conversation conversation;
  final ChatMessage message;
}

/// A contact channel the advertiser verified and agreed to show: `phone`, `whatsapp`, `telegram` or `viber`.
class ContactChannel {
  const ContactChannel({required this.kind, required this.value});

  final String kind;
  final String value;

  @override
  bool operator ==(Object other) => other is ContactChannel && other.kind == kind && other.value == value;

  @override
  int get hashCode => Object.hash(kind, value);
}
