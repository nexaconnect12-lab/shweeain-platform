import 'dart:convert';

import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_riverpod/misc.dart' show Override;
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shweeain_mobile/app/app.dart';
import 'package:shweeain_mobile/core/api/api_client.dart';
import 'package:shweeain_mobile/core/api/api_config.dart';
import 'package:shweeain_mobile/core/auth/auth_config.dart';
import 'package:shweeain_mobile/core/auth/authenticator.dart';
import 'package:shweeain_mobile/core/design/theme.dart';
import 'package:shweeain_mobile/core/settings/app_settings.dart';
import 'package:shweeain_mobile/features/messages/state/messaging_state.dart';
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

class _FixedSettings extends AppSettingsNotifier {
  _FixedSettings(this._initial);

  final AppSettings _initial;

  @override
  AppSettings build() => _initial;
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
/// listings).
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
  List<Override> overrides = const [],
}) async {
  setSurface(tester, size, textScale: textScale);
  final fake = api ?? FakeApi();
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        appSettingsProvider.overrideWith(() => _FixedSettings(AppSettings(locale: locale, themeMode: themeMode))),
        apiConfigProvider.overrideWithValue(ApiConfig(apiBaseUrl: testApiBase)),
        httpClientProvider.overrideWithValue(fake.client),
        // Signed out unless a test overrides these: no browser and no platform keystore in tests.
        authConfigProvider.overrideWithValue(testAuthConfig),
        authenticatorProvider.overrideWithValue(authenticator ?? FakeAuthenticator()),
        tokenStoreProvider.overrideWithValue(tokenStore ?? MemoryTokenStore()),
        exportFilesProvider.overrideWithValue(exportFiles ?? NoExportFiles()),
        liveSocketFactoryProvider.overrideWithValue(fake.live),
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

/// Loads the app's fonts so that golden images show real glyphs instead of
/// boxes. Latin text uses the bundled Noto Sans Myanmar (it includes Latin)
/// under the test platform's default family name, unless [latin] is false.
Future<void> loadAppFonts({bool latin = true}) async {
  final manifest = json.decode(await rootBundle.loadString('FontManifest.json')) as List<dynamic>;
  for (final family in manifest.cast<Map<String, dynamic>>()) {
    final loader = FontLoader(family['family'] as String);
    for (final font in (family['fonts'] as List<dynamic>).cast<Map<String, dynamic>>()) {
      loader.addFont(rootBundle.load(font['asset'] as String));
    }
    await loader.load();
  }

  if (!latin) return;
  final roboto = FontLoader('Roboto')..addFont(rootBundle.load('assets/fonts/noto_sans_myanmar/NotoSansMyanmar.ttf'));
  await roboto.load();
}
