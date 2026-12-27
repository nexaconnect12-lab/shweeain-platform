import 'dart:async';
import 'dart:convert';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:material_ui/material_ui.dart';

import 'app_settings.dart';

/// Keeps the language and appearance on this phone. They belong to the phone, not to an account: signing out keeps
/// them.
abstract interface class AppSettingsStore {
  Future<AppSettings> read();

  Future<void> write(AppSettings settings);
}

class DeviceAppSettingsStore implements AppSettingsStore {
  const DeviceAppSettingsStore([this._storage = const FlutterSecureStorage()]);

  static const _key = 'app.settings';

  /// The app opens with the phone's own settings rather than wait longer than this.
  static const readLimit = Duration(seconds: 2);

  final FlutterSecureStorage _storage;

  @override
  Future<AppSettings> read() async {
    try {
      return AppSettingsCodec.decode(await _storage.read(key: _key).timeout(readLimit));
    } on Exception {
      return const AppSettings();
    }
  }

  @override
  Future<void> write(AppSettings settings) async {
    try {
      await _storage.write(key: _key, value: AppSettingsCodec.encode(settings));
    } on Exception {
      // The choice still holds until the app closes.
    }
  }
}

/// The stored form. Whatever cannot be read follows the phone.
abstract final class AppSettingsCodec {
  static String encode(AppSettings settings) =>
      jsonEncode({'language': settings.locale?.languageCode, 'appearance': settings.themeMode.name});

  static AppSettings decode(String? text) {
    if (text == null) {
      return const AppSettings();
    }

    try {
      final json = jsonDecode(text);
      if (json is! Map) {
        return const AppSettings();
      }

      return AppSettings(
        locale: switch (json['language']) {
          'en' => const Locale('en'),
          'my' => const Locale('my'),
          _ => null,
        },
        themeMode: ThemeMode.values.asNameMap()[json['appearance']] ?? ThemeMode.system,
      );
    } on FormatException {
      return const AppSettings();
    }
  }
}

final appSettingsStoreProvider = Provider<AppSettingsStore>((_) => const DeviceAppSettingsStore());

/// What the phone kept; `main` reads it before the first page is drawn, so that no other language flashes up.
final storedAppSettingsProvider = Provider<AppSettings>((_) => const AppSettings());
