import 'dart:async';
import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shweeain_mobile/core/api/api_client.dart';
import 'package:shweeain_mobile/core/api/api_config.dart';
import 'package:shweeain_mobile/core/auth/authenticator.dart';
import 'package:shweeain_mobile/features/account/data/account_data.dart';

import '../../helpers/fake_api.dart';
import '../../helpers/fake_auth.dart';
import '../../helpers/test_app.dart';

class _MemoryExportFiles implements ExportFiles {
  List<int>? saved;
  final List<String> shared = [];
  int clears = 0;
  bool failShare = false;

  @override
  Future<String> save(Stream<List<int>> content) async {
    saved = await content.expand((c) => c).toList();
    return 'export.zip';
  }

  @override
  Future<void> share(String path, {Rect? origin}) async {
    if (failShare) {
      throw Exception('no share sheet');
    }

    shared.add(path);
  }

  @override
  Future<void> clear() async {
    clears++;
    saved = null;
  }
}

void main() {
  late FakeApi api;
  late FakeAuthenticator auth;
  late _MemoryExportFiles files;

  Future<void> open(WidgetTester tester, {Locale locale = const Locale('en'), double textScale = 1, Size? size}) async {
    await pumpApp(
      tester,
      locale: locale,
      api: api,
      authenticator: auth,
      size: size ?? const Size(400, 1400),
      textScale: textScale,
      tokenStore: MemoryTokenStore(refreshToken: 'stored'),
      exportFiles: files,
    );
    final l10n = await stringsFor(locale);
    await tester.tap(find.text(l10n.accountTitle).last);
    await tester.pumpAndSettle();
    await tester.ensureVisible(find.text(l10n.accountDataTitle));
    await tester.pumpAndSettle();
    await tester.tap(find.text(l10n.accountDataTitle));
    await tester.pumpAndSettle();
  }

  /// The end of a stream arrives outside the test's fake clock, so give it a moment of real time.
  Future<void> download(WidgetTester tester) async {
    await tester.tap(find.text('Download my data'));
    for (var i = 0; i < 5; i++) {
      await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 10)));
      await tester.pump();
    }

    await tester.pumpAndSettle();
  }

  List<String> sent(String method) => [
    for (final r in api.requests)
      if (r.method == method && r.url.path.startsWith('/profile/v1/me/')) r.url.path,
  ];

  setUp(() {
    api = FakeApi();
    auth = FakeAuthenticator();
    files = _MemoryExportFiles();
  });

  testWidgets('deleting says what happens, needs a new sign-in, shows the date and can be cancelled', (tester) async {
    api.profile.staleTokens = 1; // the restored session is not a recent sign-in
    await open(tester);
    expect(find.textContaining('14 days to change your mind'), findsOneWidget);
    expect(find.textContaining('at most 30 days'), findsOneWidget);

    await tester.tap(find.widgetWithText(OutlinedButton, 'Delete account'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Cancel'));
    await tester.pumpAndSettle();
    expect(auth.identityChecks, 0);

    await tester.tap(find.widgetWithText(OutlinedButton, 'Delete account'));
    await tester.pumpAndSettle();
    await tester.tap(find.widgetWithText(TextButton, 'Delete account'));
    await tester.pumpAndSettle();
    expect(auth.identityChecks, 1);
    expect(sent('POST'), ['/profile/v1/me/deletion']);
    expect(find.textContaining('planned for Jan 7, 2027 and is finished by Jan 23, 2027'), findsOneWidget);
    expect(find.textContaining('report'), findsNothing); // a delay must not hint at a report

    await tester.tap(find.text('Keep my account'));
    await tester.pumpAndSettle();
    expect(auth.identityChecks, 1);
    expect(sent('DELETE'), ['/profile/v1/me/deletion']);
    expect(find.textContaining('Your account stays'), findsOneWidget);
    expect(find.widgetWithText(OutlinedButton, 'Delete account'), findsOneWidget);
  });

  testWidgets('posting stops when deletion is requested and works again at once after keeping the account', (
    tester,
  ) async {
    api.profile
      ..advertiserType = 'owner'
      ..acceptedVersion = 1;
    Future<void> tab(String name) async {
      await tester.tap(find.text(name).last);
      await tester.pumpAndSettle();
    }

    await open(tester);
    await tab('Post');
    expect(find.text('New ad'), findsOneWidget);

    await tab('Account');
    await tester.tap(find.widgetWithText(OutlinedButton, 'Delete account'));
    await tester.pumpAndSettle();
    await tester.tap(find.widgetWithText(TextButton, 'Delete account'));
    await tester.pumpAndSettle();
    await tab('Post');
    expect(find.text('New ad'), findsNothing);
    await tester.tap(find.text('Open advertiser profile'));
    await tester.pumpAndSettle();
    // The declarations are accepted, so the page must not ask for them.
    expect(find.text('Accept the declarations.'), findsNothing);
    expect(find.textContaining('cannot post right now'), findsOneWidget);

    await tester.pageBack();
    await tester.pumpAndSettle();
    await tester.tap(find.text('Your data'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Keep my account'));
    await tester.pumpAndSettle();
    await tab('Post');
    expect(find.text('New ad'), findsOneWidget);
  });

  testWidgets('the export needs a new sign-in and goes to the share sheet', (tester) async {
    api.profile.staleTokens = 1;
    await open(tester);
    expect(files.clears, greaterThanOrEqualTo(2)); // leftovers go when the app starts and when the page opens
    await download(tester);
    expect(auth.identityChecks, 1);
    expect(files.saved, api.profile.exportBytes);
    expect(files.shared, ['export.zip']);

    files.failShare = true;
    await download(tester);
    expect(files.saved, isNull); // not kept when sharing failed
    expect(find.byType(SnackBar), findsOneWidget);
  });

  for (final (name, change, message) in <(String, void Function(FakeAuthenticator), String?)>[
    ('closing the browser', (a) => a.cancelSignIn = true, null),
    ('another account', (a) => a.subject = 'user-2', 'You signed in to a different account. Nothing was changed.'),
    ('no connection to the sign-in', (a) => a.failSignIn = AuthFailure.unavailable, 'unavailable'),
  ]) {
    testWidgets('$name stops the export and the deletion', (tester) async {
      await open(tester);
      change(auth);
      await tester.tap(find.text('Download my data'));
      await tester.pumpAndSettle();
      await tester.tap(find.widgetWithText(OutlinedButton, 'Delete account'));
      await tester.pumpAndSettle();
      await tester.tap(find.widgetWithText(TextButton, 'Delete account'));
      await tester.pumpAndSettle();
      expect(sent('POST'), isEmpty);
      final l10n = await stringsFor(const Locale('en'));
      final expected = message == 'unavailable' ? l10n.signInUnavailable : message;
      expect(find.byType(SnackBar), expected == null ? findsNothing : findsOneWidget);
      if (expected != null) {
        expect(find.text(expected), findsOneWidget);
      }
      // The old session goes on with its own tokens.
      expect(find.widgetWithText(OutlinedButton, 'Delete account'), findsOneWidget);
    });
  }

  testWidgets('signing out deletes a shared export', (tester) async {
    await open(tester);
    await download(tester);
    expect(files.saved, isNotNull);
    await tester.tap(find.byType(BackButton));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Sign out'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Sign out').last);
    await tester.pumpAndSettle();
    expect(files.saved, isNull);
  });

  testWidgets('without a connection the page says so and can try again', (tester) async {
    api.offlinePaths.add('/profile/v1/account-policy');
    await open(tester);
    final l10n = await stringsFor(const Locale('en'));
    expect(find.text(l10n.errorOfflineTitle), findsOneWidget);
    api.offlinePaths.clear();
    await tester.tap(find.text(l10n.tryAgain));
    await tester.pumpAndSettle();
    expect(find.text('Download my data'), findsOneWidget);
  });

  testWidgets('the page fits in Myanmar on a small phone with large text', (tester) async {
    api.profile.deletionScheduledFor = '2027-01-07T02:00:00Z';
    await open(tester, locale: const Locale('my'), size: const Size(320, 640), textScale: 2);
    expect(tester.takeException(), isNull);
  });

  group('the file on the device', () {
    late Directory temporary;
    late DeviceExportFiles device;

    setUp(() async {
      final root = await Directory.systemTemp.createTemp('export-test');
      temporary = await Directory('${root.path}/code_cache').create();
      device = DeviceExportFiles(temporary: temporary);
      addTearDown(() => root.delete(recursive: true));
    });

    final end = [0x50, 0x4b, 0x05, 0x06, ...List.filled(18, 0)];

    test('a complete file is kept until it is cleared, with the copy made for sharing', () async {
      final path = await device.save(
        Stream.fromIterable([
          [1, 2, 3],
          end,
        ]),
      );
      expect(await File(path).readAsBytes(), [1, 2, 3, ...end]);
      final copy = await File('${temporary.parent.path}/cache/share_plus/shweeain-data.zip').create(recursive: true);
      await device.clear();
      expect(File(path).existsSync(), isFalse);
      expect(copy.existsSync(), isFalse);
    });

    test('one being written is neither cleared nor replaced', () async {
      final content = StreamController<List<int>>();
      final saving = device.save(content.stream);
      content.add([1]);
      await Future<void>.delayed(const Duration(milliseconds: 50));
      await device.clear();
      await expectLater(device.save(Stream.value(end)), throwsStateError);
      content.add(end);
      await content.close();
      expect(await File(await saving).readAsBytes(), [1, ...end]);
    });

    test('a download that broke off is an error and leaves nothing behind', () async {
      await expectLater(device.save(Stream.value([1, 2, 3])), throwsA(isA<ApiException>()));
      await expectLater(device.save(Stream.value(List.filled(100, 7))), throwsA(isA<ApiException>()));
      await expectLater(
        device.save(
          Stream.fromFutures([
            Future.value([1]),
            Future.error(const ApiException(ApiFailure.offline)),
          ]),
        ),
        throwsA(isA<ApiException>()),
      );
      expect(Directory('${temporary.path}/data-export').existsSync(), isFalse);
    });
  });

  group('download', () {
    ApiClient client(Future<http.StreamedResponse> Function(http.BaseRequest request) answer) => ApiClient(
      MockClient.streaming((request, _) => answer(request)),
      config: ApiConfig(apiBaseUrl: testApiBase),
      tokens: ({bool forceRefresh = false}) async => forceRefresh ? 'new' : 'old',
    );
    Future<List<int>> all(Stream<List<int>> s) => s.expand((c) => c).toList();

    test('refreshes once after a 401, never follows redirects and passes the content on', () async {
      final seen = <String?>[];
      final api = client((request) async {
        expect(request.followRedirects, isFalse);
        seen.add(request.headers['Authorization']);
        return http.StreamedResponse(Stream.value([1, 2]), seen.length == 1 ? 401 : 200);
      });
      expect(await api.download('/profile/v1/me/export', all, maxBytes: 10), [1, 2]);
      expect(seen, ['Bearer old', 'Bearer new']);
    });

    test('stops at the limit, on silence and on problems', () async {
      final big = client(
        (_) async => http.StreamedResponse(
          Stream.fromIterable([
            [1, 2],
            [3, 4],
          ]),
          200,
        ),
      );
      await expectLater(big.download('/x', all, maxBytes: 3), throwsA(isA<ApiException>()));
      final silent = client((_) async => http.StreamedResponse(StreamController<List<int>>().stream, 200));
      await expectLater(
        silent.download('/x', all, maxBytes: 3, idle: const Duration(milliseconds: 20)),
        throwsA(isA<ApiException>().having((e) => e.failure, 'failure', ApiFailure.timeout)),
      );
      final refused = client(
        (_) async => http.StreamedResponse(Stream.value('{"code":"auth.recent_sign_in_required"}'.codeUnits), 403),
      );
      await expectLater(
        refused.download('/x', all, maxBytes: 3),
        throwsA(isA<ApiException>().having((e) => e.code, 'code', 'auth.recent_sign_in_required')),
      );
    });
  });

  test('the subject comes from the access token, and anything else is null', () {
    expect(AppAuthAuthenticator.subjectOf('h.eyJzdWIiOiJhYmMifQ.s'), 'abc');
    expect(AppAuthAuthenticator.subjectOf('opaque'), isNull);
    expect(AppAuthAuthenticator.subjectOf('a.b.c'), isNull);
  });
}
