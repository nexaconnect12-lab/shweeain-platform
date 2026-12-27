import 'dart:async';

import 'package:flutter/services.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shweeain_mobile/core/routing/app_routes.dart';
import 'package:shweeain_mobile/core/settings/app_settings.dart';
import 'package:shweeain_mobile/core/settings/app_settings_store.dart';
import 'package:shweeain_mobile/features/account/account_page.dart';

import '../../helpers/fake_auth.dart';
import '../../helpers/test_app.dart';

/// Answers every call with [answer].
class _Storage implements FlutterSecureStorage {
  const _Storage(this.answer);

  final Future<String?> Function() answer;

  @override
  dynamic noSuchMethod(Invocation invocation) => answer();
}

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();
  const store = DeviceAppSettingsStore();

  (String?, ThemeMode) parts(AppSettings s) => (s.locale?.languageCode, s.themeMode);

  test('the phone gives back what was chosen, "same as the phone" too', () async {
    FlutterSecureStorage.setMockInitialValues({});
    expect(parts(await store.read()), (null, ThemeMode.system));
    await store.write(const AppSettings(locale: Locale('my'), themeMode: ThemeMode.dark));
    expect(parts(await store.read()), ('my', ThemeMode.dark));
    await store.write(const AppSettings());
    expect(parts(await store.read()), (null, ThemeMode.system));
  });

  test('what cannot be understood follows the phone', () {
    for (final text in [null, '', 'x', '[]', '"my"', '{}', '{"language":"fr","appearance":"pink"}', '{"language":1}']) {
      expect(parts(AppSettingsCodec.decode(text)), (null, ThemeMode.system), reason: '$text');
    }
    expect(parts(AppSettingsCodec.decode('{"language":"my","appearance":"pink"}')), ('my', ThemeMode.system));
  });

  group('a phone whose storage', () {
    test('fails still opens the app', () async {
      final store = DeviceAppSettingsStore(_Storage(() => throw PlatformException(code: 'broken')));
      expect(parts(await store.read()), (null, ThemeMode.system));
      await store.write(const AppSettings(locale: Locale('my')));
    });

    testWidgets('never answers does not hold the app back', (tester) async {
      final store = DeviceAppSettingsStore(_Storage(() => Completer<String?>().future));
      AppSettings? read;
      unawaited(store.read().then((s) => read = s));
      await tester.pump(const Duration(seconds: 1));
      expect(read, isNull);
      await tester.pump(DeviceAppSettingsStore.readLimit);
      expect(parts(read!), (null, ThemeMode.system));
    });
  });

  testWidgets('choices on the account page are kept, and signing out keeps them', (tester) async {
    final kept = MemoryAppSettingsStore();
    await pumpApp(
      tester,
      start: AppRoutes.account,
      settingsStore: kept,
      size: const Size(400, 2000),
      tokenStore: MemoryTokenStore(refreshToken: 'stored'),
    );
    expect(find.byType(AccountPage), findsOneWidget);
    final en = await stringsFor(const Locale('en'));
    await tester.tap(find.text(en.languageMyanmar));
    await tester.pumpAndSettle();
    final my = await stringsFor(const Locale('my'));
    await tester.tap(find.text(my.appearanceDark));
    await tester.pumpAndSettle();
    expect(parts(await kept.read()), ('my', ThemeMode.dark));

    await tester.tap(find.text(my.signOutButton));
    await tester.pumpAndSettle();
    await tester.tap(find.text(my.signOutButton).last);
    await tester.pumpAndSettle();
    expect(find.text(my.signInButton), findsWidgets);
    expect(parts(await kept.read()), ('my', ThemeMode.dark));
  });
}
