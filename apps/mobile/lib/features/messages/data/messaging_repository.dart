import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/api/api_client.dart';
import 'messaging_models.dart';

/// Conversations, reports and contact reveals (Core.Api `/messaging/v1`, Phase 17). Signed-in users only.
abstract interface class MessagingRepository {
  Future<ConversationPage> conversations({String? cursor});

  Future<int> unreadCount();

  /// Sends the first message about a listing or request; continues the conversation if there is one.
  Future<SentMessage> start({required SubjectKind kind, required String subjectId, required String body});

  /// The conversation the person already started about a listing or request; null when there is none.
  Future<String?> findStarted({required SubjectKind kind, required String subjectId});

  Future<MessagePage> messages(String conversationId, {int? beforeSeq});

  /// [replyToId] is the message it answers.
  Future<SentMessage> send(String conversationId, String body, {String? replyToId});

  /// Sets the person's reaction to a message; null removes it.
  Future<void> react(String conversationId, String messageId, MessageReaction? reaction);

  /// Changes the text of the person's own message.
  Future<ChatMessage> edit(String conversationId, String messageId, String body);

  /// Deletes the person's own message for both people.
  Future<void> deleteMessage(String conversationId, String messageId);

  /// Deletes a message for this person only.
  Future<void> hideMessage(String conversationId, String messageId);

  /// Marks a message with the person's star, or takes it away.
  Future<void> star(String conversationId, String messageId, {required bool starred});

  /// The person's messages with a star, latest star first.
  Future<StarredPage> starred({String? cursor});

  /// Keeps a conversation at the top of the person's list, or no longer.
  Future<void> pin(String conversationId, {required bool pinned});

  Future<void> markRead(String conversationId, int seq);

  Future<void> hide(String conversationId);

  Future<void> block(String conversationId);

  Future<void> report(String conversationId, {required ReportReason reason, String? messageId, bool block = false});

  Future<List<ContactChannel>> revealContact(String listingId);
}

class HttpMessagingRepository implements MessagingRepository {
  HttpMessagingRepository(this._api);

  final ApiClient _api;

  static const _base = '/messaging/v1';

  @override
  Future<ConversationPage> conversations({String? cursor}) async {
    final json = await _api.getJson('$_base/conversations', query: {'cursor': ?cursor}, authenticated: true);
    return _parse(
      () => ConversationPage(
        items: [for (final item in json['items']! as List) ?Conversation.fromJson(item)],
        nextCursor: json['nextCursor'] as String?,
      ),
    );
  }

  @override
  Future<int> unreadCount() async {
    final json = await _api.getJson('$_base/unread-count', authenticated: true);
    return _parse(() => (json['count']! as num).toInt());
  }

  @override
  Future<SentMessage> start({required SubjectKind kind, required String subjectId, required String body}) async {
    final json = await _api.postJson('$_base/conversations', {
      'subjectKind': kind.wire,
      'subjectId': _id(subjectId),
      'body': body,
    }, authenticated: true);
    return _sent(json);
  }

  @override
  Future<String?> findStarted({required SubjectKind kind, required String subjectId}) async {
    try {
      final json = await _api.getJson(
        '$_base/conversations/about',
        query: {'subjectKind': kind.wire, 'subjectId': _id(subjectId)},
        authenticated: true,
      );
      final id = _parse(() => json['conversationId'] as String?);
      return id;
    } on ApiException catch (e) {
      // A server from before this call: writing still continues the conversation there.
      if (e.failure == ApiFailure.notFound) {
        return null;
      }

      rethrow;
    }
  }

  @override
  Future<MessagePage> messages(String conversationId, {int? beforeSeq}) async {
    final json = await _api.getJson(
      '$_base/conversations/${_id(conversationId)}/messages',
      query: {'before': ?beforeSeq?.toString()},
      authenticated: true,
    );
    return _parse(
      () => MessagePage(
        conversation: Conversation.fromJson(json['conversation']) ?? (throw const FormatException()),
        items: [for (final item in json['items']! as List) ?ChatMessage.fromJson(item)],
        nextBeforeSeq: (json['nextBeforeSeq'] as num?)?.toInt(),
      ),
    );
  }

  @override
  Future<SentMessage> send(String conversationId, String body, {String? replyToId}) async {
    final json = await _api.postJson('$_base/conversations/${_id(conversationId)}/messages', {
      'body': body,
      if (replyToId != null) 'replyToId': _id(replyToId),
    }, authenticated: true);
    return _sent(json);
  }

  @override
  Future<void> react(String conversationId, String messageId, MessageReaction? reaction) => _api.putJson(
    '$_base/conversations/${_id(conversationId)}/messages/${_id(messageId)}/reaction',
    {'reaction': reaction?.name},
    authenticated: true,
  );

  @override
  Future<ChatMessage> edit(String conversationId, String messageId, String body) async {
    final json = await _api.putJson('$_base/conversations/${_id(conversationId)}/messages/${_id(messageId)}', {
      'body': body,
    }, authenticated: true);
    return _parse(() => ChatMessage.fromJson(json) ?? (throw const FormatException()));
  }

  @override
  Future<void> deleteMessage(String conversationId, String messageId) =>
      _api.delete('$_base/conversations/${_id(conversationId)}/messages/${_id(messageId)}', authenticated: true);

  @override
  Future<void> hideMessage(String conversationId, String messageId) => _api.postJson(
    '$_base/conversations/${_id(conversationId)}/messages/${_id(messageId)}/hide',
    null,
    authenticated: true,
  );

  @override
  Future<void> star(String conversationId, String messageId, {required bool starred}) =>
      _switch('$_base/conversations/${_id(conversationId)}/messages/${_id(messageId)}/star', on: starred);

  @override
  Future<StarredPage> starred({String? cursor}) async {
    final json = await _api.getJson('$_base/starred', query: {'cursor': ?cursor}, authenticated: true);
    return _parse(
      () => StarredPage(
        items: [for (final item in json['items']! as List) ?StarredMessage.fromJson(item)],
        nextCursor: json['nextCursor'] as String?,
      ),
    );
  }

  @override
  Future<void> pin(String conversationId, {required bool pinned}) =>
      _switch('$_base/conversations/${_id(conversationId)}/pin', on: pinned);

  Future<void> _switch(String path, {required bool on}) =>
      on ? _api.putJson(path, const {}, authenticated: true) : _api.delete(path, authenticated: true);

  @override
  Future<void> markRead(String conversationId, int seq) =>
      _api.postJson('$_base/conversations/${_id(conversationId)}/read', {'seq': seq}, authenticated: true);

  @override
  Future<void> hide(String conversationId) =>
      _api.postJson('$_base/conversations/${_id(conversationId)}/hide', null, authenticated: true);

  @override
  Future<void> block(String conversationId) =>
      _api.postJson('$_base/conversations/${_id(conversationId)}/block', null, authenticated: true);

  @override
  Future<void> report(String conversationId, {required ReportReason reason, String? messageId, bool block = false}) =>
      _api.postJson('$_base/conversations/${_id(conversationId)}/report', {
        'reason': reason.wire,
        if (messageId != null) 'messageId': _id(messageId),
        'block': block,
      }, authenticated: true);

  @override
  Future<List<ContactChannel>> revealContact(String listingId) async {
    final json = await _api.postJson('$_base/listings/${_id(listingId)}/contact', null, authenticated: true);
    return _parse(
      () => [
        for (final item in json['channels']! as List)
          if (item is Map && item['kind'] is String && item['value'] is String)
            ContactChannel(kind: item['kind']! as String, value: item['value']! as String),
      ],
    );
  }

  SentMessage _sent(Map<String, Object?> json) => _parse(
    () => SentMessage(
      conversation: Conversation.fromJson(json['conversation']) ?? (throw const FormatException()),
      message: ChatMessage.fromJson(json['message']) ?? (throw const FormatException()),
    ),
  );

  static final _uuid = RegExp(r'^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$');

  static String _id(String id) => _uuid.hasMatch(id) ? id : throw const ApiException(ApiFailure.invalid);

  static T _parse<T>(T Function() parse) {
    try {
      return parse();
    } on FormatException {
      throw const ApiException(ApiFailure.server);
    } on TypeError {
      throw const ApiException(ApiFailure.server);
    }
  }
}

final messagingRepositoryProvider = Provider<MessagingRepository>(
  (ref) => HttpMessagingRepository(ref.watch(apiClientProvider)),
);
