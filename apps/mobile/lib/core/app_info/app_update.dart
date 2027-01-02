import 'dart:async';

import 'package:flutter/foundation.dart' show TargetPlatform, defaultTargetPlatform;
import 'package:flutter/services.dart';
import 'package:flutter/widgets.dart' show AppLifecycleListener;
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';

import '../api/api_client.dart';
import 'app_version.dart';

/// What the server says about the installed version.
enum AppUpdate {
  /// Current, or not known: without an answer nobody is asked to do anything.
  none,

  /// The store has a newer one.
  ready,

  /// Too old to be used.
  needed,
}

class AppUpdateState {
  const AppUpdateState({this.update = AppUpdate.none, this.newestBuild = 0, this.putAwayBuild = 0});

  final AppUpdate update;
  final int newestBuild;

  /// "Not now" was chosen for this build; the notice comes back with a newer one.
  final int putAwayBuild;

  bool get showNotice => update == AppUpdate.ready && newestBuild > putAwayBuild;
}

/// Remembers "Not now" on this phone.
abstract interface class UpdateNoticeStore {
  Future<int> read();

  Future<void> write(int build);
}

class DeviceUpdateNoticeStore implements UpdateNoticeStore {
  const DeviceUpdateNoticeStore([this._storage = const FlutterSecureStorage()]);

  static const _key = 'app.update_put_away';

  final FlutterSecureStorage _storage;

  @override
  Future<int> read() async {
    try {
      return int.tryParse(await _storage.read(key: _key).timeout(const Duration(seconds: 2)) ?? '') ?? 0;
    } on Exception {
      return 0;
    }
  }

  @override
  Future<void> write(int build) async {
    try {
      await _storage.write(key: _key, value: '$build');
    } on Exception {
      // The notice stays away until the app closes.
    }
  }
}

final updateNoticeStoreProvider = Provider<UpdateNoticeStore>((_) => const DeviceUpdateNoticeStore());

final updateClockProvider = Provider<DateTime Function()>((_) => DateTime.now);

/// Asks the server which versions are current (`GET /profile/v1/app-versions`): at the start, and when the app comes
/// back to the front an hour or more after the last answer. The request says nothing about the phone or its version.
class AppUpdateNotifier extends Notifier<AppUpdateState> {
  static const askAgainAfter = Duration(hours: 1);

  DateTime? _answered;
  bool _asking = false;

  @override
  AppUpdateState build() {
    final lifecycle = AppLifecycleListener(onResume: () => unawaited(_ask()));
    ref.onDispose(lifecycle.dispose);
    unawaited(Future.microtask(_ask));
    return const AppUpdateState();
  }

  Future<void> putAway() async {
    final build = state.newestBuild;
    state = AppUpdateState(update: state.update, newestBuild: build, putAwayBuild: build);
    await ref.read(updateNoticeStoreProvider).write(build);
  }

  Future<void> _ask() async {
    final now = ref.read(updateClockProvider)();
    if (_asking || (_answered != null && now.difference(_answered!) < askAgainAfter)) {
      return;
    }

    _asking = true;
    try {
      final installed = buildNumberOf(await ref.read(appVersionProvider.future));
      if (installed == null || !ref.mounted) {
        return;
      }

      final json = await ref.read(apiClientProvider).getJson('/profile/v1/app-versions');
      if (!ref.mounted) {
        return;
      }

      final putAway = await ref.read(updateNoticeStoreProvider).read();
      if (!ref.mounted) {
        return;
      }

      _answered = now;
      // Each store counts its own builds: an iPhone must never follow the numbers for Android.
      final platform = defaultTargetPlatform == TargetPlatform.iOS ? 'ios' : 'android';
      final (newest, oldest) = switch (json[platform]) {
        {'newestBuild': final int newest, 'oldestBuild': final int oldest} => (newest, oldest),
        _ => (0, 0),
      };
      state = AppUpdateState(
        update: installed < oldest
            ? AppUpdate.needed
            : installed < newest
            ? AppUpdate.ready
            : AppUpdate.none,
        newestBuild: newest,
        putAwayBuild: putAway,
      );
    } on ApiException {
      // Asked again the next time the app comes to the front.
    } finally {
      _asking = false;
    }
  }
}

final appUpdateProvider = NotifierProvider<AppUpdateNotifier, AppUpdateState>(AppUpdateNotifier.new);

/// Our page in the phone's app store (MainActivity.kt; not on iOS yet); false when nothing can open it.
Future<bool> openAppStore() async {
  try {
    return await appInfoChannel.invokeMethod<bool>('openStore') ?? false;
  } on PlatformException {
    return false;
  } on MissingPluginException {
    return false;
  }
}

final openAppStoreProvider = Provider<Future<bool> Function()>((_) => openAppStore);
