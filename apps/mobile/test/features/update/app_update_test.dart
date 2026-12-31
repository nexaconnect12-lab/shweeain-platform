import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shweeain_mobile/core/app_info/app_update.dart';
import 'package:shweeain_mobile/core/app_info/app_version.dart';
import 'package:shweeain_mobile/core/routing/app_routes.dart';
import 'package:shweeain_mobile/features/shell/app_shell.dart';

import '../../helpers/fake_api.dart';
import '../../helpers/test_app.dart';

/// The notice about a newer version, and the page of a version that is too old.
void main() {
  const path = '/profile/v1/app-versions';
  const ready = 'A new version is ready';
  const needed = 'Please update TohEain';

  late FakeApi api;
  late MemoryNoticeStore store;
  late DateTime now;
  late int opened;
  late bool storeOpens;

  setUp(() {
    api = FakeApi();
    store = MemoryNoticeStore();
    now = DateTime(2027);
    opened = 0;
    storeOpens = true;
  });

  int asked() => api.requests.where((r) => r.url.path == path).length;

  Future<void> start(
    WidgetTester tester, {
    String? version = '1.0.0 (20)',
    String page = AppRoutes.search,
    Locale locale = const Locale('en'),
    ThemeMode mode = ThemeMode.light,
    Size size = const Size(400, 2400),
    double textScale = 1,
  }) => pumpApp(
    tester,
    api: api,
    start: page,
    locale: locale,
    themeMode: mode,
    size: size,
    textScale: textScale,
    updateNotice: store,
    overrides: [
      appVersionProvider.overrideWith((_) => version),
      updateClockProvider.overrideWithValue(() => now),
      openAppStoreProvider.overrideWithValue(() async {
        opened++;
        return storeOpens;
      }),
    ],
  );

  Future<void> comeBack(WidgetTester tester) async {
    for (final state in [
      AppLifecycleState.inactive,
      AppLifecycleState.hidden,
      AppLifecycleState.paused,
      AppLifecycleState.hidden,
      AppLifecycleState.inactive,
      AppLifecycleState.resumed,
    ]) {
      tester.binding.handleAppLifecycleStateChanged(state);
    }
    await tester.pumpAndSettle();
  }

  test('reads the build number of a version', () {
    expect(buildNumberOf('1.0.0 (20)'), 20);
    for (final unreadable in [null, '', '1.0.0', '1.0.0 (x)', '(20) 1.0.0']) {
      expect(buildNumberOf(unreadable), isNull, reason: '$unreadable');
    }
  });

  testWidgets('a current version, a newer one and a silent server show nothing', (tester) async {
    for (final (newest, oldest) in [(20, 20), (19, 0), (0, 0)]) {
      api
        ..newestBuild = newest
        ..oldestBuild = oldest;
      await tester.pumpWidget(const SizedBox());
      await start(tester);
      expect(find.text(ready), findsNothing);
      expect(find.text(needed), findsNothing);
    }
    expect(asked(), 3);
    expect(api.requests.where((r) => r.url.path == path).first.headers.keys, isNot(contains('authorization')));
  });

  testWidgets('without a connection, or on a phone that does not say its version, the app works as usual', (
    tester,
  ) async {
    api
      ..oldestBuild = 30
      ..newestBuild = 30
      ..offlinePaths.add(path);
    await start(tester);
    expect(find.byType(AppShell), findsOneWidget);
    expect(find.text(needed), findsNothing);

    api.offlinePaths.clear();
    await tester.pumpWidget(const SizedBox());
    final before = asked();
    await start(tester, version: null);
    expect(find.byType(AppShell), findsOneWidget);
    expect(asked(), before);
  });

  testWidgets('a newer version: the notice opens the store', (tester) async {
    api.newestBuild = 21;
    await start(tester);
    expect(find.text(ready), findsOneWidget);
    await tester.tap(find.text('Update'));
    await tester.pumpAndSettle();
    expect(opened, 1);
    expect(find.byType(SnackBar), findsNothing);

    storeOpens = false;
    await tester.tap(find.text('Update'));
    await tester.pumpAndSettle();
    expect(find.textContaining('Google Play did not open'), findsOneWidget);
  });

  testWidgets('"Not now" lasts until the next version; the account tab still offers the update', (tester) async {
    api.newestBuild = 21;
    await start(tester);
    await tester.tap(find.text('Not now'));
    await tester.pumpAndSettle();
    expect(find.text(ready), findsNothing);
    expect(store.build, 21);

    await tester.tap(find.text('Account').last);
    await tester.pumpAndSettle();
    await tester.tap(find.textContaining(ready));
    expect(opened, 1);

    await tester.pumpWidget(const SizedBox());
    await start(tester);
    expect(find.text(ready), findsNothing);

    api.newestBuild = 22;
    await tester.pumpWidget(const SizedBox());
    await start(tester);
    expect(find.text(ready), findsOneWidget);
  });

  testWidgets('a version too old shows only the page for updating', (tester) async {
    api
      ..newestBuild = 22
      ..oldestBuild = 21;
    for (final page in [AppRoutes.search, AppRoutes.account, AppRoutes.listing(listingId(1))]) {
      await tester.pumpWidget(const SizedBox());
      await start(tester, page: page);
      expect(find.text(needed), findsOneWidget);
      expect(find.byType(AppShell), findsNothing);
      expect(find.byType(NavigationBar), findsNothing);
    }
    await tester.tap(find.text('Update'));
    await tester.pumpAndSettle();
    expect(opened, 1);

    storeOpens = false;
    await tester.tap(find.text('Update'));
    await tester.pumpAndSettle();
    expect(find.textContaining('Google Play did not open'), findsOneWidget);

    // The back button leaves the app; it does not lead to the pages behind.
    final calls = <String>[];
    tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(SystemChannels.platform, (call) async {
      calls.add(call.method);
      return null;
    });
    addTearDown(() => tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(SystemChannels.platform, null));
    await tester.binding.handlePopRoute();
    await tester.pumpAndSettle();
    expect(calls, contains('SystemNavigator.pop'));
    expect(find.text(needed), findsOneWidget);
  });

  testWidgets('an iPhone follows its own numbers, never those for Android', (tester) async {
    api
      ..newestBuild = 30
      ..oldestBuild = 30;
    for (final (ios, notice, page) in [
      (null, false, false),
      ((20, 20), false, false),
      ((21, 0), true, false),
      ((21, 21), false, true),
    ]) {
      api.iosBuilds = ios;
      await tester.pumpWidget(const SizedBox());
      await start(tester);
      expect(find.text(ready), notice ? findsOneWidget : findsNothing, reason: '$ios');
      expect(find.text(needed), page ? findsOneWidget : findsNothing, reason: '$ios');
    }
  }, variant: TargetPlatformVariant.only(TargetPlatform.iOS));

  testWidgets('an iPhone is told of the App Store', (tester) async {
    api.iosBuilds = (21, 21);
    storeOpens = false;
    await start(tester);
    expect(find.textContaining('Update it in the App Store'), findsOneWidget);
    await tester.tap(find.text('Update'));
    await tester.pumpAndSettle();
    expect(find.textContaining('The App Store did not open'), findsOneWidget);
    expect(find.textContaining('Google Play'), findsNothing);
  }, variant: TargetPlatformVariant.only(TargetPlatform.iOS));

  testWidgets('an Android phone does not follow the numbers for the iPhone', (tester) async {
    api.iosBuilds = (30, 30);
    await start(tester);
    expect(find.text(ready), findsNothing);
    expect(find.text(needed), findsNothing);
  }, variant: TargetPlatformVariant.only(TargetPlatform.android));

  testWidgets('asks again when the app comes back after an hour, and lets people in again', (tester) async {
    await start(tester);
    api
      ..newestBuild = 21
      ..oldestBuild = 21;
    now = now.add(const Duration(minutes: 59));
    await comeBack(tester);
    expect(asked(), 1);

    now = now.add(const Duration(minutes: 1));
    await comeBack(tester);
    expect(asked(), 2);
    expect(find.text(needed), findsOneWidget);

    api
      ..newestBuild = 0
      ..oldestBuild = 0;
    now = now.add(const Duration(hours: 1));
    await comeBack(tester);
    expect(find.text(needed), findsNothing);
    expect(find.byType(AppShell), findsOneWidget);
  });

  testWidgets('after a failed question it asks at the next return', (tester) async {
    api
      ..newestBuild = 21
      ..offlinePaths.add(path);
    await start(tester);
    api.offlinePaths.clear();
    await comeBack(tester);
    expect(find.text(ready), findsOneWidget);
  });

  testWidgets('the store is opened by the phone', (tester) async {
    final messenger = tester.binding.defaultBinaryMessenger;
    addTearDown(() => messenger.setMockMethodCallHandler(appInfoChannel, null));
    messenger.setMockMethodCallHandler(appInfoChannel, (call) async => call.method == 'openStore');
    expect(await openAppStore(), isTrue);
    for (final error in [PlatformException(code: 'x'), MissingPluginException()]) {
      messenger.setMockMethodCallHandler(appInfoChannel, (_) async => throw error);
      expect(await openAppStore(), isFalse, reason: '$error');
    }
  });

  group('accessibility', () {
    for (final oldest in [0, 21]) {
      for (final locale in const [Locale('en'), Locale('my')]) {
        for (final mode in const [ThemeMode.light, ThemeMode.dark]) {
          testWidgets('oldest $oldest ${locale.languageCode} ${mode.name}', (tester) async {
            final handle = tester.ensureSemantics();
            api
              ..newestBuild = 21
              ..oldestBuild = oldest;
            await start(tester, locale: locale, mode: mode);
            await expectLater(tester, meetsGuideline(androidTapTargetGuideline));
            await expectLater(tester, meetsGuideline(iOSTapTargetGuideline));
            await expectLater(tester, meetsGuideline(labeledTapTargetGuideline));
            await expectLater(tester, meetsGuideline(textContrastGuideline));
            handle.dispose();
          });
        }

        testWidgets('oldest $oldest ${locale.languageCode} double text on a small phone', (tester) async {
          api
            ..newestBuild = 21
            ..oldestBuild = oldest;
          await start(tester, locale: locale, size: const Size(320, 640), textScale: 2);
          expect(tester.takeException(), isNull);
          expect(find.text((await stringsFor(locale)).updateAction, skipOffstage: false), findsOneWidget);
        });
      }
    }
  });
}
