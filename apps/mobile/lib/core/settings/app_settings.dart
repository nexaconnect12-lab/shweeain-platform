import 'dart:async';
import 'dart:ui' show PlatformDispatcher;

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import 'app_settings_store.dart';

/// Language and appearance chosen in the app. Null locale means the phone's.
///
/// Kept on the phone ([AppSettingsStore]), not in the account (K-59).
@immutable
class AppSettings {
  const AppSettings({this.locale, this.themeMode = ThemeMode.system});

  final Locale? locale;
  final ThemeMode themeMode;

  /// The language the app shows, `my` or `en`: the chosen one, else the phone's. For texts made outside the app
  /// (sign-in pages, e-mails, pushes).
  String get language => (locale ?? PlatformDispatcher.instance.locale).languageCode == 'my' ? 'my' : 'en';
}

class AppSettingsNotifier extends Notifier<AppSettings> {
  @override
  AppSettings build() => ref.watch(storedAppSettingsProvider);

  void setLocale(Locale? locale) => _set(AppSettings(locale: locale, themeMode: state.themeMode));

  void setThemeMode(ThemeMode mode) => _set(AppSettings(locale: state.locale, themeMode: mode));

  void _set(AppSettings settings) {
    state = settings;
    unawaited(ref.read(appSettingsStoreProvider).write(settings));
  }
}

final appSettingsProvider = NotifierProvider<AppSettingsNotifier, AppSettings>(AppSettingsNotifier.new);
