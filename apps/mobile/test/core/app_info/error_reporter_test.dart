import 'dart:async';
import 'dart:convert';
import 'dart:io';

import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:shweeain_mobile/core/api/api_client.dart';
import 'package:shweeain_mobile/core/api/api_config.dart';
import 'package:shweeain_mobile/core/app_info/error_reporter.dart';

const _release = '''
Warning: This VM has been configured to produce stack traces that violate the Dart standard.
*** *** *** *** *** *** *** *** *** *** *** *** *** *** *** ***
pid: 4242, tid: 139, name 1.ui
os: android arch: arm64 comp: yes sim: no
build_id: '0123456789abcdef'
isolate_dso_base: 7a1b2c0000, vm_dso_base: 7a1b2c0000
    #00 abs 0000007a1b6a2b10 virt 00000000004a2b10 _kDartIsolateSnapshotInstructions+0x1e2b10
<asynchronous suspension>
    #01 abs 0000007a1b6a2c20 _kDartIsolateSnapshotInstructions+0x1e2c20
''';

void main() {
  final sent = <http.Request>[];
  ErrorReporter reporter({int? build = 30, bool offline = false}) => ErrorReporter(
    api: ApiClient(
      MockClient((request) async {
        sent.add(request);
        return offline ? throw http.ClientException('offline') : http.Response('', 204);
      }),
      config: ApiConfig(apiBaseUrl: Uri.parse('https://api.test/')),
    ),
    build: () async => build,
  );
  setUp(sent.clear);

  test('sends where it failed, and nothing that was typed or that names the phone', () async {
    final errors = reporter()..page = () => '/search/listing/:id';
    await errors.report(const FormatException('my secret text', 'my secret text'), StackTrace.fromString(_release));
    final request = sent.single;
    expect(request.url.path, '/feedback/v1/app-errors');
    expect(request.headers.keys.map((k) => k.toLowerCase()), isNot(contains('authorization')));
    expect(jsonDecode(request.body), {
      'platform': 'android',
      'build': 30,
      'kind': 'format_exception',
      'page': '/search/listing/:id',
      'trace': [
        '*** *** *** *** *** *** *** *** *** *** *** *** *** *** *** ***',
        'os: android arch: arm64 comp: yes sim: no',
        "build_id: '0123456789abcdef'",
        '#00 abs 00000000004a2b10 virt 00000000004a2b10 _kDartIsolateSnapshotInstructions+0x1e2b10',
        '<asynchronous suspension>',
        '#01 abs 0000000000000000 virt 0000000000000000 _kDartIsolateSnapshotInstructions+0x1e2c20',
      ].join('\n'),
    });
  });

  test('reads a trace with names, drops other lines, and has an end', () {
    expect(
      ErrorReporter.traceOf(
        '#0      _Page.build (package:shweeain_mobile/a.dart:12:3)\nCall Ko Aung\n#1  x (file:///home/me/a.dart:1:1)',
      ),
      '#0      _Page.build (package:shweeain_mobile/a.dart:12:3)',
    );
    expect(ErrorReporter.traceOf('Call Ko Aung\n<asynchronous suspension>'), '');
    final long = [for (var i = 0; i < 500; i++) '#$i      f (package:a/${'b' * 190}.dart:1:1)'].join('\n');
    expect(ErrorReporter.traceOf(long).length, lessThanOrEqualTo(8000));
  });

  test('no connection and refusals are not errors of the app; an unreadable answer is', () {
    for (final error in <Object>[
      const ApiException(ApiFailure.offline),
      const ApiException(ApiFailure.notFound, status: 404),
      const ApiException(ApiFailure.server, status: 503),
      const SocketException('x'),
      TimeoutException('x'),
      http.ClientException('x'),
    ]) {
      expect(ErrorReporter.kindOf(error), isNull, reason: '$error');
    }

    expect(ErrorReporter.kindOf(const ApiException(ApiFailure.server)), 'unreadable_answer');
    expect(ErrorReporter.kindOf(const ApiException(ApiFailure.server, status: 200)), 'unreadable_answer');
    expect(ErrorReporter.kindOf(StateError('x')), 'state_error');
    expect(ErrorReporter.kindOf(RangeError('x')), 'range_error');
    expect(ErrorReporter.kindOf(PlatformException(code: 'x')), 'platform_exception');
    expect(ErrorReporter.kindOf('x'), 'other');
  });

  test('the same error is sent once, and only a few in one start', () async {
    final errors = reporter();
    for (var i = 0; i < 20; i++) {
      await errors.report(StateError('x'), StackTrace.fromString('#0      f (package:a/a.dart:${i ~/ 2}:1)'));
    }

    expect(sent, hasLength(5));
  });

  test('nothing goes wrong offline, without a version, without a trace or with a page that has an ID', () async {
    final trace = StackTrace.fromString(_release);
    await reporter(offline: true).report(StateError('x'), trace);
    sent.clear();
    await reporter(build: null).report(StateError('x'), trace);
    await reporter().report(StateError('x'), null);
    expect(sent, isEmpty);
    await (reporter()..page = () => '/search/listing/0191').report(StateError('x'), trace);
    await (reporter()..page = () => throw StateError('no page')).report(StateError('x'), trace);
    expect(sent.map((r) => (jsonDecode(r.body) as Map)['page']), ['/', '/']);
  });

  test('hears about errors that a page only shows', () async {
    final broken = FutureProvider<int>((_) async => throw StateError('x'), retry: (_, _) => null);
    final container = ProviderContainer(observers: [ErrorObserver(reporter())]);
    addTearDown(container.dispose);
    await expectLater(container.read(broken.future), throwsStateError);
    await pumpEventQueue();
    expect((jsonDecode(sent.single.body) as Map)['kind'], 'state_error');
  });
}
