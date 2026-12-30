import 'dart:async';
import 'dart:convert';

import 'package:http/http.dart' as http;
import 'package:shweeain_mobile/features/messages/data/messaging_live.dart';

/// An in-memory version of the Core.Api messaging endpoints (Phase 17), from the signed-in person's side, with the
/// rules the app relies on: signed-in only, one conversation per subject, read positions, hiding, blocking and contact
/// reveals limited to consented channels. Synthetic data only.
class FakeMessagingServer {
  final List<Map<String, Object?>> conversations = [];

  /// Messages by conversation ID, oldest first.
  final Map<String, List<Map<String, Object?>>> messages = {};

  /// Consented contact channels by listing ID.
  final Map<String, List<Map<String, String>>> contacts = {};

  /// Bodies the app sent, decoded, with the path.
  final List<(String, Map<String, Object?>)> sent = [];

  /// Code returned (with 403/409/429) for the next start or send, then cleared.
  String? refuseNextSend;

  /// A server from before the "conversation about this ad" call.
  bool olderServer = false;

  int maxPinned = 5;
  int pageSize = 30;
  int messagePageSize = 50;
  int _ids = 0;

  String _id(int prefix) =>
      '00000000-0000-7000-${prefix.toString().padLeft(4, '0')}-${(++_ids).toRadixString(16).padLeft(12, '0')}';

  /// Adds a conversation; [mine] lists which of its messages (in order) the signed-in person sent.
  Map<String, Object?> addConversation({
    String kind = 'listing',
    String? subjectId,
    String role = 'starter',
    String? titleEn = 'Common room near Bishan',
    String? titleMy = 'ဘိရှန်အနီး အခန်း',
    List<String> texts = const ['Hello'],
    List<bool>? mine,
    int unread = 0,
    int otherReadSeq = 0,
    bool canSend = true,
    String at = '2026-12-20T02:00:00Z',
  }) {
    final id = _id(8000);
    final list = <Map<String, Object?>>[
      for (var i = 0; i < texts.length; i++)
        {
          'id': _id(8100),
          'conversationId': id,
          'seq': i + 1,
          'mine': mine?[i] ?? false,
          'body': texts[i],
          'sentAt': at,
          // Real time: the app compares it with the clock.
          if (mine?[i] ?? false)
            'editableUntil': DateTime.now().toUtc().add(const Duration(minutes: 15)).toIso8601String(),
        },
    ];
    messages[id] = list;
    final conversation = {
      'id': id,
      'subjectKind': kind,
      'subjectId': subjectId ?? _id(8200),
      'role': role,
      'titleEn': titleEn,
      'titleMy': titleMy,
      'lastMessageAt': at,
      'lastMessage': list.isEmpty ? null : list.last['body'],
      'lastMessageMine': list.isEmpty ? false : list.last['mine'],
      'unread': unread,
      'lastSeq': list.length,
      'otherReadSeq': otherReadSeq,
      'pinned': false,
      'canSend': canSend,
      'hidden': false,
    };
    conversations.insert(0, conversation);
    return conversation;
  }

  int get unread => conversations.where((c) => c['hidden'] != true).fold(0, (sum, c) => sum + (c['unread']! as int));

  Map<String, Object?> _view(Map<String, Object?> c, {bool withCanSend = false}) => {
    for (final e in c.entries)
      if (e.key != 'hidden' && (e.key != 'canSend' || withCanSend)) e.key: e.value,
    if (!withCanSend) 'canSend': null,
  };

  Map<String, Object?> _append(Map<String, Object?> c, String body, {Object? replyToId}) {
    final list = messages[c['id']]!;
    final quoted = list.where((m) => m['id'] == replyToId).firstOrNull;
    final message = {
      'id': _id(8100),
      'conversationId': c['id'],
      'seq': list.length + 1,
      'mine': true,
      'body': body,
      'sentAt': '2026-12-20T03:00:00Z',
      'replyTo': quoted == null ? null : {'id': quoted['id'], 'mine': quoted['mine'], 'body': quoted['body']},
    };
    list.add(message);
    c
      ..['lastSeq'] = list.length
      ..['lastMessage'] = body
      ..['lastMessageMine'] = true
      ..['lastMessageAt'] = message['sentAt']
      ..['unread'] = 0
      ..['hidden'] = false;
    conversations
      ..remove(c)
      ..insert(0, c);
    return message;
  }

  (int, Object?)? _refusal() {
    final code = refuseNextSend;
    if (code == null) {
      return null;
    }

    refuseNextSend = null;
    final status = switch (code) {
      'messaging.daily_limit' => 429,
      'messaging.blocked' || 'messaging.email_unverified' => 403,
      _ => 409,
    };
    return (status, {'status': status, 'code': code});
  }

  (int, Object?) handle(http.Request request, {required bool signedIn}) {
    if (!signedIn) {
      return (401, {'status': 401});
    }

    final path = request.url.path;
    final method = request.method;
    final body = request.body.isEmpty ? const <String, Object?>{} : jsonDecode(request.body) as Map<String, Object?>;
    if (method == 'POST' || method == 'PUT') {
      sent.add((path, body));
    }

    if (path == '/messaging/v1/unread-count') {
      return (200, {'count': unread});
    }

    if (path == '/messaging/v1/conversations' && method == 'GET') {
      final visible = conversations.where((c) => c['hidden'] != true).toList()
        ..sort((a, b) {
          final (x, y) = (a['pinned'] == true, b['pinned'] == true);
          return x == y ? conversations.indexOf(a) - conversations.indexOf(b) : (x ? -1 : 1);
        });
      final start = int.tryParse(request.url.queryParameters['cursor'] ?? '') ?? 0;
      final page = visible.skip(start).take(pageSize).toList();
      final next = start + pageSize < visible.length ? '${start + pageSize}' : null;
      return (
        200,
        {
          'items': [for (final c in page) _view(c)],
          'nextCursor': next,
        },
      );
    }

    if (path == '/messaging/v1/conversations' && method == 'POST') {
      if (_refusal() case final refusal?) {
        return refusal;
      }

      final existing = conversations
          .where(
            (c) =>
                c['subjectKind'] == body['subjectKind'] &&
                c['subjectId'] == body['subjectId'] &&
                c['role'] == 'starter',
          )
          .firstOrNull;
      final c =
          existing ??
          addConversation(
            kind: body['subjectKind']! as String,
            subjectId: body['subjectId']! as String,
            texts: const [],
          );
      final message = _append(c, body['body']! as String);
      return (existing == null ? 201 : 200, {'conversation': _view(c, withCanSend: true), 'message': message});
    }

    if (path == '/messaging/v1/conversations/about') {
      final query = request.url.queryParameters;
      final started = conversations.where(
        (c) =>
            c['subjectKind'] == query['subjectKind'] && c['subjectId'] == query['subjectId'] && c['role'] == 'starter',
      );
      return olderServer ? (404, {'status': 404}) : (200, {'conversationId': started.firstOrNull?['id']});
    }

    if (path == '/messaging/v1/starred') {
      final starred = [
        for (final c in conversations)
          for (final m in messages[c['id']]!)
            if (m['starred'] == true) (c, m),
      ]..sort((a, b) => (b.$2['starredAt']! as int) - (a.$2['starredAt']! as int));
      final start = int.tryParse(request.url.queryParameters['cursor'] ?? '') ?? 0;
      return (
        200,
        {
          'items': [
            for (final (c, m) in starred.skip(start).take(pageSize))
              {
                for (final k in ['subjectKind', 'role', 'titleEn', 'titleMy']) k: c[k],
                'message': m,
              },
          ],
          'nextCursor': start + pageSize < starred.length ? '${start + pageSize}' : null,
        },
      );
    }

    final match = RegExp(r'^/messaging/v1/conversations/([0-9a-f-]{36})/(\w+)$').firstMatch(path);
    if (match != null) {
      final c = conversations.where((c) => c['id'] == match[1]).firstOrNull;
      if (c == null) {
        return (404, {'status': 404, 'code': 'messaging.not_found'});
      }

      final list = messages[c['id']]!;
      switch ((match[2], method)) {
        case ('messages', 'GET'):
          final before = int.tryParse(request.url.queryParameters['before'] ?? '');
          final older = list.where((m) => before == null || (m['seq']! as int) < before).toList().reversed.toList();
          final page = older.take(messagePageSize).toList();
          final next = older.length > messagePageSize ? page.last['seq'] : null;
          return (200, {'conversation': _view(c, withCanSend: true), 'items': page, 'nextBeforeSeq': next});
        case ('messages', 'POST'):
          if (_refusal() case final refusal?) {
            return refusal;
          }

          if (c['canSend'] != true) {
            return (403, {'status': 403, 'code': 'messaging.blocked'});
          }

          final message = _append(c, body['body']! as String, replyToId: body['replyToId']);
          return (201, {'conversation': _view(c, withCanSend: true), 'message': message});
        case ('read', 'POST'):
          c['unread'] = 0;
          return (204, null);
        case ('pin', 'PUT' || 'DELETE'):
          if (method == 'PUT' && conversations.where((c) => c['pinned'] == true).length >= maxPinned) {
            return (409, {'status': 409, 'code': 'messaging.pin_limit'});
          }

          c['pinned'] = method == 'PUT';
          return (204, null);
        case ('hide', 'POST'):
          c
            ..['pinned'] = false
            ..['hidden'] = true
            ..['unread'] = 0;
          return (204, null);
        case ('block', 'POST'):
          c['canSend'] = false;
          return (204, null);
        case ('report', 'POST'):
          if (body['block'] == true) {
            c['canSend'] = false;
          }

          return (204, null);
      }
    }

    final own = RegExp(r'^/messaging/v1/conversations/([0-9a-f-]{36})/messages/([0-9a-f-]{36})$').firstMatch(path);
    if (own != null) {
      if (_refusal() case final refusal?) {
        return refusal;
      }

      final list = messages[own[1]]!;
      final message = list.firstWhere((m) => m['id'] == own[2]);
      final c = conversations.firstWhere((c) => c['id'] == own[1]);
      if (method == 'DELETE') {
        sent.add((path, {'method': 'DELETE'}));
        message
          ..['body'] = ''
          ..['deleted'] = true
          ..['editableUntil'] = null;
      } else {
        message
          ..['body'] = body['body']
          ..['edited'] = true;
      }

      if (list.last == message) {
        c
          ..['lastMessage'] = method == 'DELETE' ? null : body['body']
          ..['lastMessageDeleted'] = method == 'DELETE';
      }

      return method == 'DELETE' ? (204, null) : (200, message);
    }

    final one = RegExp(r'^/messaging/v1/conversations/([0-9a-f-]{36})/messages/([0-9a-f-]{36})/(reaction|hide|star)$')
        .firstMatch(path);
    if (one != null) {
      if (_refusal() case final refusal?) {
        return refusal;
      }

      final list = messages[one[1]]!;
      final message = list.firstWhere((m) => m['id'] == one[2]);
      if (one[3] == 'reaction') {
        message['myReaction'] = body['reaction'];
      } else if (one[3] == 'star') {
        message
          ..['starred'] = method == 'PUT'
          ..['starredAt'] = ++_ids;
      } else {
        list.remove(message);
        conversations.firstWhere((c) => c['id'] == one[1])['lastMessage'] = list.lastOrNull?['body'];
      }

      return (204, null);
    }

    final reveal = RegExp(r'^/messaging/v1/listings/([0-9a-f-]{36})/contact$').firstMatch(path);
    if (reveal != null && method == 'POST') {
      if (_refusal() case final refusal?) {
        return refusal;
      }

      return (200, {'channels': contacts[reveal[1]] ?? const []});
    }

    return (404, {'status': 404});
  }
}

/// Live hub connections in tests: completes the SignalR handshake and lets a test push server events. Never opens a
/// socket.
class FakeLiveSockets implements LiveSocketFactory {
  final List<FakeLiveSocket> opened = [];

  /// The URLs and tokens the app connected with.
  final List<(Uri, String)> connections = [];

  /// When true, connecting fails (no live connection: screens poll instead).
  bool refuse = false;

  @override
  Future<LiveSocket> open(Uri url, String token) async {
    connections.add((url, token));
    if (refuse) {
      throw StateError('refused');
    }

    final socket = FakeLiveSocket();
    opened.add(socket);
    return socket;
  }

  /// Sends a hub invocation (`message` or `read`) to every open connection.
  void push(String target, Object argument) {
    for (final socket in opened.where((s) => !s.closed)) {
      socket.serverSends(
        '${jsonEncode({
          'type': 1,
          'target': target,
          'arguments': [argument],
        })}\u001e',
      );
    }
  }
}

class FakeLiveSocket implements LiveSocket {
  final StreamController<String> _frames = StreamController<String>();
  final List<String> received = [];
  bool closed = false;

  @override
  Stream<String> get frames => _frames.stream;

  void serverSends(String frame) => _frames.add(frame);

  /// The connection drops (server restart, network change).
  void serverCloses() {
    closed = true;
    unawaited(_frames.close());
  }

  @override
  void send(String text) {
    received.add(text);
    if (text.startsWith('{"protocol":"json"')) {
      // The handshake reply and a first frame split across two reads, as a real socket may do.
      _frames
        ..add('{')
        ..add('}\u001e');
    }
  }

  @override
  Future<void> close() async {
    closed = true;
    unawaited(_frames.close());
  }
}
