import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:shweeain_mobile/core/map/map_picture_client.dart';

void main() {
  final asked = <String>[];
  final answers = <Completer<http.Response>>[];
  late MapPictureClient client;

  setUp(() {
    asked.clear();
    answers.clear();
    client = MapPictureClient(
      MockClient((request) {
        asked.add(request.url.path);
        answers.add(Completer());
        return answers.last.future;
      }),
      atOnce: 2,
      patience: const Duration(milliseconds: 50),
    );
  });

  Future<http.Response> get(String path, {Future<void>? until}) async => http.Response.fromStream(
    await client.send(http.AbortableRequest('GET', Uri.https('map.test', path), abortTrigger: until)),
  );

  test('only a few pictures are fetched at the same time, in their order', () async {
    final all = [
      for (final p in ['a', 'b', 'c']) get(p),
    ];
    await pumpEventQueue();
    expect(asked, ['/a', '/b']);

    answers[1].complete(http.Response('B', 200, headers: {'etag': '1'}));
    await pumpEventQueue();
    expect(asked, ['/a', '/b', '/c']);
    answers[0].complete(http.Response('A', 200));
    answers[2].complete(http.Response('', 404));

    final results = await Future.wait(all);
    expect([for (final r in results) (r.statusCode, r.body)], [(200, 'A'), (200, 'B'), (404, '')]);
    expect(results[1].headers['etag'], '1');
  });

  test('a picture the map no longer needs leaves the queue without a request', () async {
    final gone = Completer<void>();
    final a = get('a');
    final b = get('b');
    final c = expectLater(get('c', until: gone.future), throwsA(isA<http.RequestAbortedException>()));
    final d = get('d');
    await pumpEventQueue();
    gone.complete();
    answers[0].complete(http.Response('A', 200));
    await c;
    await a;
    await pumpEventQueue();
    expect(asked, ['/a', '/b', '/d']);
    answers[1].complete(http.Response('B', 200));
    answers[2].complete(http.Response('D', 200));
    expect((await b).body + (await d).body, 'BD');
  });

  test('requests that fail or hang give their place to the next ones', () async {
    final a = expectLater(get('a'), throwsA(isA<http.ClientException>()));
    final b = expectLater(get('b'), throwsA(isA<TimeoutException>()));
    final c = get('c');
    final d = get('d');
    await pumpEventQueue();
    answers[0].completeError(http.ClientException('no network'));
    await a;
    await pumpEventQueue();
    expect(asked, ['/a', '/b', '/c']);
    answers[2].complete(http.Response('C', 200));
    await pumpEventQueue();
    expect(asked, ['/a', '/b', '/c', '/d']);
    answers[3].complete(http.Response('D', 200));
    expect((await c).body + (await d).body, 'CD');
    await b;
  });
}
