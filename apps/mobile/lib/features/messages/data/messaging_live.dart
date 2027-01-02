import 'dart:async';
import 'dart:convert';
import 'dart:io' show WebSocket;

import 'messaging_models.dart';

/// A change pushed by the server while the app is connected (ADR-0017).
sealed class LiveEvent {
  const LiveEvent();
}

/// A new message in one of the person's conversations (theirs too, from another device).
class LiveMessage extends LiveEvent {
  const LiveMessage(this.message);

  final ChatMessage message;
}

/// A message was edited or deleted for everyone.
class LiveChanged extends LiveEvent {
  const LiveChanged(this.message);

  final ChatMessage message;
}

/// The other person has read a conversation up to [seq].
class LiveRead extends LiveEvent {
  const LiveRead(this.conversationId, this.seq);

  final String conversationId;
  final int seq;
}

/// Someone in the conversation set, changed or removed their reaction to a message.
class LiveReaction extends LiveEvent {
  const LiveReaction(this.conversationId, this.messageId, {required this.mine, required this.other});

  final String conversationId;
  final String messageId;
  final MessageReaction? mine;
  final MessageReaction? other;
}

/// The person deleted a message for themselves (here or on another device).
class LiveHidden extends LiveEvent {
  const LiveHidden(this.conversationId, this.messageId);

  final String conversationId;
  final String messageId;
}

/// A text WebSocket. Behind an interface so tests never open a socket.
abstract interface class LiveSocket {
  Stream<String> get frames;

  void send(String text);

  Future<void> close();
}

abstract interface class LiveSocketFactory {
  /// Opens [url] with the access token in the `Authorization` header (never in the URL, so it is never logged).
  Future<LiveSocket> open(Uri url, String token);
}

class IoLiveSocketFactory implements LiveSocketFactory {
  const IoLiveSocketFactory({this.timeout = const Duration(seconds: 10)});

  final Duration timeout;

  @override
  Future<LiveSocket> open(Uri url, String token) async {
    final socket = await WebSocket.connect(
      url.toString(),
      headers: {'Authorization': 'Bearer $token'},
    ).timeout(timeout);
    return _IoLiveSocket(socket);
  }
}

class _IoLiveSocket implements LiveSocket {
  _IoLiveSocket(this._socket);

  final WebSocket _socket;

  @override
  Stream<String> get frames => _socket.where((data) => data is String).cast<String>();

  @override
  void send(String text) => _socket.add(text);

  @override
  Future<void> close() => _socket.close();
}

/// The SignalR JSON protocol, the little of it the app needs: the handshake, pings both ways, and the server's
/// invocations (`message`, `changed`, `read`, `reaction`, `hidden`). The app never calls the hub; everything it does goes through
/// the HTTP API.
class LiveSession {
  LiveSession._(this._socket, this._events);

  static const _separator = '\u001e';

  /// The server closes a connection it has not heard from for 30 seconds, and pings every 15.
  static const pingInterval = Duration(seconds: 15);

  /// Nothing from the server for this long means the connection is dead (a half-open socket): it is closed, and the
  /// app reconnects and polls meanwhile.
  static const serverTimeout = Duration(seconds: 35);

  final Stopwatch _sinceLastFrame = Stopwatch();

  final LiveSocket _socket;
  final StreamController<LiveEvent> _events;
  Timer? _ping;
  StreamSubscription<String>? _frames;

  /// Events until the connection ends; the stream then closes (with an error when the handshake was refused).
  Stream<LiveEvent> get events => _events.stream;

  /// Connects to `<api>/messaging/v1/hub` (ws or wss to match the API address) and completes after the handshake.
  static Future<LiveSession> connect(LiveSocketFactory factory, Uri apiBase, String token) async {
    final url = apiBase.resolve('messaging/v1/hub').replace(scheme: apiBase.scheme == 'https' ? 'wss' : 'ws');
    final socket = await factory.open(url, token);
    final events = StreamController<LiveEvent>();
    final session = LiveSession._(socket, events);
    final handshake = Completer<void>();
    final buffer = StringBuffer();
    session._frames = socket.frames.listen(
      (frame) {
        session._sinceLastFrame.reset();
        buffer.write(frame);
        var text = buffer.toString();
        var end = text.indexOf(_separator);
        while (end >= 0) {
          session._record(text.substring(0, end), handshake);
          text = text.substring(end + 1);
          end = text.indexOf(_separator);
        }

        buffer
          ..clear()
          ..write(text);
      },
      onError: (Object _) => session._end(handshake),
      onDone: () => session._end(handshake),
      cancelOnError: true,
    );
    socket.send('{"protocol":"json","version":1}$_separator');
    try {
      await handshake.future.timeout(const Duration(seconds: 10));
    } on Object {
      await session.close();
      rethrow;
    }

    session._sinceLastFrame.start();
    session._ping = Timer.periodic(pingInterval, (_) {
      if (session._sinceLastFrame.elapsed > serverTimeout) {
        unawaited(session.close());
        return;
      }

      socket.send('{"type":6}$_separator');
    });
    return session;
  }

  void _record(String text, Completer<void> handshake) {
    final Object? json;
    try {
      json = jsonDecode(text);
    } on FormatException {
      return;
    }

    if (json is! Map) {
      return;
    }

    if (!handshake.isCompleted) {
      json['error'] == null ? handshake.complete() : handshake.completeError(StateError('handshake refused'));
      return;
    }

    switch (json['type']) {
      case 1:
        final arguments = json['arguments'];
        final first = arguments is List && arguments.isNotEmpty ? arguments.first : null;
        switch (json['target']) {
          case 'message':
            final message = ChatMessage.fromJson(first);
            if (message != null) {
              _events.add(LiveMessage(message));
            }
          case 'changed':
            final message = ChatMessage.fromJson(first);
            if (message != null) {
              _events.add(LiveChanged(message));
            }
          case 'read':
            if (first is Map && first['conversationId'] is String && first['seq'] is num) {
              _events.add(LiveRead(first['conversationId']! as String, (first['seq']! as num).toInt()));
            }
          case 'reaction':
            if (first is Map && first['conversationId'] is String && first['messageId'] is String) {
              _events.add(
                LiveReaction(
                  first['conversationId']! as String,
                  first['messageId']! as String,
                  mine: MessageReaction.parse(first['myReaction']),
                  other: MessageReaction.parse(first['otherReaction']),
                ),
              );
            }
          case 'hidden':
            if (first is Map && first['conversationId'] is String && first['messageId'] is String) {
              _events.add(LiveHidden(first['conversationId']! as String, first['messageId']! as String));
            }
        }
      case 7:
        // Close message from the server (for example the token expired).
        unawaited(close());
    }
  }

  void _end(Completer<void> handshake) {
    if (!handshake.isCompleted) {
      handshake.completeError(StateError('closed before the handshake'));
    }

    _ping?.cancel();
    if (!_events.isClosed) {
      unawaited(_events.close());
    }
  }

  Future<void> close() async {
    _ping?.cancel();
    final frames = _frames;
    _frames = null;
    try {
      // The socket first, so it is closed even if the rest waits.
      await _socket.close();
    } finally {
      await frames?.cancel();
      if (!_events.isClosed) {
        await _events.close();
      }
    }
  }
}
