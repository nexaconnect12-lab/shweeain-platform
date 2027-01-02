import 'dart:convert';

import 'package:flutter/services.dart';
import 'package:flutter_map/flutter_map.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_riverpod/misc.dart' show Override;
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shweeain_mobile/app/app.dart';
import 'package:shweeain_mobile/app/router.dart';
import 'package:shweeain_mobile/core/api/api_client.dart';
import 'package:shweeain_mobile/core/api/api_config.dart';
import 'package:shweeain_mobile/core/app_info/app_update.dart';
import 'package:shweeain_mobile/core/auth/auth_config.dart';
import 'package:shweeain_mobile/core/auth/authenticator.dart';
import 'package:shweeain_mobile/core/design/theme.dart';
import 'package:shweeain_mobile/core/map/map_config.dart';
import 'package:shweeain_mobile/core/routing/app_routes.dart';
import 'package:shweeain_mobile/core/settings/app_settings.dart';
import 'package:shweeain_mobile/core/settings/app_settings_store.dart';
import 'package:shweeain_mobile/features/messages/state/messaging_state.dart';
import 'package:shweeain_mobile/features/search/data/recent_search_store.dart';
import 'package:shweeain_mobile/features/search/data/search_filter.dart';
import 'package:shweeain_mobile/l10n/generated/app_localizations.dart';

import 'package:shweeain_mobile/features/account/data/account_data.dart';

import 'fake_api.dart';
import 'fake_auth.dart';

/// Widget tests touch neither files nor the share sheet.
class NoExportFiles implements ExportFiles {
  @override
  Future<String> save(Stream<List<int>> content) => throw UnsupportedError('No files in widget tests.');

  @override
  Future<void> share(String path, {Rect? origin}) => throw UnsupportedError('No share sheet in widget tests.');

  @override
  Future<void> clear() async {}
}

/// The last searches, kept in the form the phone stores them.
class MemoryRecentSearchStore implements RecentSearchStore {
  String? text;

  @override
  Future<List<SearchFilter>> read() async => RecentSearchCodec.decode(text);

  @override
  Future<void> write(List<SearchFilter> searches) async => text = RecentSearchCodec.encode(searches);
}

/// The language and appearance, kept in the form the phone stores them.
class MemoryAppSettingsStore implements AppSettingsStore {
  MemoryAppSettingsStore([this.text]);

  String? text;

  @override
  Future<AppSettings> read() async => AppSettingsCodec.decode(text);

  @override
  Future<void> write(AppSettings settings) async => text = AppSettingsCodec.encode(settings);
}

/// The version whose update notice was put away.
class MemoryNoticeStore implements UpdateNoticeStore {
  int build = 0;

  @override
  Future<int> read() async => build;

  @override
  Future<void> write(int value) async => build = value;
}

/// Empty map pictures: tests never ask the map's maker.
class _NoTiles extends TileProvider {
  @override
  ImageProvider getImage(TileCoordinates coordinates, TileLayer options) => MemoryImage(TileProvider.transparentImage);
}

/// Sets the test surface (logical pixels) and the text scale; resets both.
void setSurface(WidgetTester tester, Size size, {double textScale = 1}) {
  tester.view
    ..devicePixelRatio = 1
    ..physicalSize = size;
  tester.platformDispatcher.textScaleFactorTestValue = textScale;
  addTearDown(tester.view.reset);
  addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
}

/// Sign-in is set up in tests, against [FakeAuthenticator].
final testAuthConfig = AuthConfig(issuer: Uri.parse('https://auth.test/realms/shweeain'));

/// The API address in tests; requests never leave the process (see [FakeApi]).
final testApiBase = Uri.parse('https://api.test/');

/// Pumps the whole app with the given language and appearance. Requests go to [api] (by default an API with no
/// listings). It opens on the results, which most tests start from; the app itself opens on the home page
/// ([AppRoutes.search]).
Future<void> pumpApp(
  WidgetTester tester, {
  Locale? locale = const Locale('en'),
  ThemeMode themeMode = ThemeMode.light,
  Size size = const Size(400, 800),
  double textScale = 1,
  FakeApi? api,
  TokenStore? tokenStore,
  Authenticator? authenticator,
  ExportFiles? exportFiles,
  RecentSearchStore? recentSearches,
  AppSettingsStore? settingsStore,
  UpdateNoticeStore? updateNotice,
  String start = AppRoutes.results,
  TileProvider Function()? mapTiles,
  List<Override> overrides = const [],
}) async {
  setSurface(tester, size, textScale: textScale);
  final fake = api ?? FakeApi();
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        storedAppSettingsProvider.overrideWithValue(AppSettings(locale: locale, themeMode: themeMode)),
        appSettingsStoreProvider.overrideWithValue(settingsStore ?? MemoryAppSettingsStore()),
        apiConfigProvider.overrideWithValue(ApiConfig(apiBaseUrl: testApiBase)),
        httpClientProvider.overrideWithValue(fake.client),
        // Signed out unless a test overrides these: no browser and no platform keystore in tests.
        authConfigProvider.overrideWithValue(testAuthConfig),
        authenticatorProvider.overrideWithValue(authenticator ?? FakeAuthenticator()),
        tokenStoreProvider.overrideWithValue(tokenStore ?? MemoryTokenStore()),
        exportFilesProvider.overrideWithValue(exportFiles ?? NoExportFiles()),
        startLocationProvider.overrideWithValue(start),
        recentSearchStoreProvider.overrideWithValue(recentSearches ?? MemoryRecentSearchStore()),
        updateNoticeStoreProvider.overrideWithValue(updateNotice ?? MemoryNoticeStore()),
        liveSocketFactoryProvider.overrideWithValue(fake.live),
        mapTilesProvider.overrideWithValue(mapTiles ?? _NoTiles.new),
        ...overrides,
      ],
      child: const ShweEainApp(),
    ),
  );
  await tester.pumpAndSettle();
}

/// Pumps one component inside a themed, localised page.
Future<void> pumpComponent(
  WidgetTester tester,
  Widget child, {
  Locale locale = const Locale('en'),
  Brightness brightness = Brightness.light,
}) async {
  final base = brightness == Brightness.light ? AppTheme.light() : AppTheme.dark();
  await tester.pumpWidget(
    MaterialApp(
      theme: AppTheme.forLocale(base, locale),
      locale: locale,
      supportedLocales: AppLocalizations.supportedLocales,
      localizationsDelegates: AppLocalizations.localizationsDelegates,
      home: Scaffold(body: Center(child: child)),
    ),
  );
  await tester.pumpAndSettle();
}

/// The strings of [locale], for assertions.
Future<AppLocalizations> stringsFor(Locale locale) => AppLocalizations.delegate.load(locale);

/// Loads the app's fonts (Inter, Roboto and Noto Sans Myanmar), so that golden images
/// show real glyphs instead of boxes, the same ones as on an Android phone.
Future<void> loadAppFonts() async {
  final manifest = json.decode(await rootBundle.loadString('FontManifest.json')) as List<dynamic>;
  for (final family in manifest.cast<Map<String, dynamic>>()) {
    final loader = FontLoader(family['family'] as String);
    for (final font in (family['fonts'] as List<dynamic>).cast<Map<String, dynamic>>()) {
      loader.addFont(rootBundle.load(font['asset'] as String));
    }
    await loader.load();
  }
}
