import 'dart:async';
import 'dart:collection';

import 'package:http/http.dart' as http;

/// Fetches map pictures a few at a time. A map asks for 15 or more at once; a new secure connection for each of them
/// stops a slow phone for seconds. What the map no longer needs leaves the queue without touching the network, and a
/// picture on its way is finished, because ending it would also close the connection the next one could use.
class MapPictureClient extends http.BaseClient {
  MapPictureClient(this._inner, {required this.atOnce, this.patience = const Duration(seconds: 20)});

  final http.Client _inner;
  final int atOnce;

  /// A connection that hangs must not hold its place for ever.
  final Duration patience;

  final _waiting = Queue<Completer<void>>();
  var _busy = 0;

  @override
  Future<http.StreamedResponse> send(http.BaseRequest request) async {
    var obsolete = false;
    if (request case http.Abortable(:final abortTrigger?)) {
      unawaited(abortTrigger.whenComplete(() => obsolete = true));
    }

    if (_busy < atOnce) {
      _busy++;
    } else {
      final turn = Completer<void>();
      _waiting.add(turn);
      await turn.future;
    }
    try {
      if (obsolete) {
        throw http.RequestAbortedException(request.url);
      }

      final plain = http.Request(request.method, request.url)..headers.addAll(request.headers);
      final answer = await _inner.send(plain).then(http.Response.fromStream).timeout(patience);
      return http.StreamedResponse(
        http.ByteStream.fromBytes(answer.bodyBytes),
        answer.statusCode,
        contentLength: answer.bodyBytes.length,
        request: request,
        headers: answer.headers,
        reasonPhrase: answer.reasonPhrase,
      );
    } finally {
      if (_waiting.isEmpty) {
        _busy--;
      } else {
        _waiting.removeFirst().complete();
      }
    }
  }

  @override
  void close() => _inner.close();
}
