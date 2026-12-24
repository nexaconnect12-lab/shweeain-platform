import 'dart:ui' show PlatformDispatcher;

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

/// Language and appearance chosen in the app. Null locale means the phone's.
///
/// Kept in memory in Phase 04. Saving it on the device, and syncing it with
/// the profile settings of Phase 11 after sign-in, comes with the app's
/// sign-in (K-59).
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
  AppSettings build() => const AppSettings();

  void setLocale(Locale? locale) => state = AppSettings(locale: locale, themeMode: state.themeMode);

  void setThemeMode(ThemeMode mode) => state = AppSettings(locale: state.locale, themeMode: mode);
}

final appSettingsProvider = NotifierProvider<AppSettingsNotifier, AppSettings>(AppSettingsNotifier.new);
