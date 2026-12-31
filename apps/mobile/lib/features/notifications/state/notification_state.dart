import 'package:flutter/widgets.dart' show AppLifecycleListener;
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/auth/auth_controller.dart';
import '../../../core/settings/app_settings.dart';
import '../../search/state/search_state.dart';
import '../data/notification_models.dart';
import '../data/notification_repository.dart';
import '../data/push_registrar.dart';

/// The inbox, newest first, a page at a time. Opening an item marks it read.
class InboxNotifier extends AsyncNotifier<InboxPage> {
  bool _loadingMore = false;

  @override
  Future<InboxPage> build() {
    // Per account: rebuilt when someone signs out or in, so one person's data is never shown to the next.
    ref.watch(authControllerProvider.select((auth) => auth.signedIn));
    return ref.watch(notificationRepositoryProvider).inbox();
  }

  Future<void> loadMore() async {
    final current = state.value;
    if (current?.nextCursor == null || _loadingMore) {
      return;
    }

    _loadingMore = true;
    try {
      final next = await ref.read(notificationRepositoryProvider).inbox(cursor: current!.nextCursor);
      if (ref.mounted) {
        final seen = {for (final item in current.items) item.id};
        state = AsyncData(
          InboxPage(
            items: [
              ...current.items,
              for (final item in next.items)
                if (seen.add(item.id)) item,
            ],
            nextCursor: next.nextCursor == current.nextCursor ? null : next.nextCursor,
            unreadCount: next.unreadCount,
          ),
        );
      }
    } finally {
      _loadingMore = false;
    }
  }

  Future<void> markRead(String id) async {
    final current = state.value;
    final item = current?.items.where((i) => i.id == id).firstOrNull;
    if (current == null || item == null || item.read) {
      return;
    }

    await ref.read(notificationRepositoryProvider).markRead(id);
    if (ref.mounted) {
      state = AsyncData(
        InboxPage(
          items: [for (final i in current.items) i.id == id ? i.markedRead() : i],
          nextCursor: current.nextCursor,
          unreadCount: (current.unreadCount - 1).clamp(0, current.unreadCount),
        ),
      );
      ref.invalidate(unreadCountProvider);
    }
  }

  Future<void> markAllRead() async {
    final current = state.value;
    await ref.read(notificationRepositoryProvider).markAllRead();
    if (ref.mounted && current != null) {
      state = AsyncData(
        InboxPage(
          items: [for (final i in current.items) i.markedRead()],
          nextCursor: current.nextCursor,
          unreadCount: 0,
        ),
      );
      ref.invalidate(unreadCountProvider);
    }
  }
}

final inboxProvider = AsyncNotifierProvider.autoDispose<InboxNotifier, InboxPage>(InboxNotifier.new, retry: noRetry);

/// How often the bell asks for its number while it is visible (build setting): the server does not tell an open app
/// about new inbox items.
const inboxPollInterval = Duration(seconds: int.fromEnvironment('SHWEEAIN_INBOX_POLL_SECONDS', defaultValue: 60));

/// The number on the bell; 0 when signed out. [InboxBell] keeps it up to date.
final unreadCountProvider = FutureProvider<int>((ref) async {
  final signedIn = ref.watch(authControllerProvider.select((auth) => auth.signedIn));
  return signedIn ? ref.watch(notificationRepositoryProvider).unreadCount() : 0;
}, retry: noRetry);

class PreferencesNotifier extends AsyncNotifier<NotificationPreferences> {
  @override
  Future<NotificationPreferences> build() {
    // Per account: rebuilt when someone signs out or in, so one person's data is never shown to the next.
    ref.watch(authControllerProvider.select((auth) => auth.signedIn));
    return ref.watch(notificationRepositoryProvider).preferences();
  }

  Future<void> change({
    bool? pushEnabled,
    bool? savedSearchAlerts,
    bool? wantedAlerts,
    bool? expiryReminders,
    bool? messages,
    bool? messageText,
  }) async {
    final updated = await ref
        .read(notificationRepositoryProvider)
        .changePreferences(
          pushEnabled: pushEnabled,
          savedSearchAlerts: savedSearchAlerts,
          wantedAlerts: wantedAlerts,
          expiryReminders: expiryReminders,
          messages: messages,
          messageText: messageText,
        );
    if (ref.mounted) {
      state = AsyncData(updated);
    }
  }
}

final notificationPreferencesProvider = AsyncNotifierProvider.autoDispose<PreferencesNotifier, NotificationPreferences>(
  PreferencesNotifier.new,
  retry: noRetry,
);

/// Registers this install for pushes while someone is signed in, in the app's language; the state is whether the phone
/// allows them. After a sign-out the registration ends, so the next person on a shared phone never gets the previous
/// one's alerts (K-122).
class DeviceRegistration extends AsyncNotifier<PushAccess> {
  /// Telling the server at sign-out may not hold the person up.
  static const unregisterTimeout = Duration(seconds: 5);

  String? _token;
  bool _uploaded = false;
  bool _asked = false;

  @override
  Future<PushAccess> build() async {
    final status = ref.watch(authControllerProvider.select((auth) => auth.status));
    final source = ref.watch(pushSourceProvider);
    // Pushes follow the app's language; with the system setting, the phone's.
    final language = ref.watch(appSettingsProvider.select((settings) => settings.language));
    if (status == AuthStatus.restoring) {
      return PushAccess.unavailable;
    }

    if (status == AuthStatus.signedOut) {
      _token = null;
      _uploaded = false;
      _asked = false;
      await source.forget();
      return PushAccess.unavailable;
    }

    // Back from the phone's settings, or online again.
    final lifecycle = AppLifecycleListener(
      onResume: () {
        if (!state.isLoading && (state.value != PushAccess.allowed || !_uploaded)) {
          ref.invalidateSelf();
        }
      },
    );
    ref.onDispose(lifecycle.dispose);

    // One question per start of the app at most.
    final ask = !_asked;
    _asked = true;
    final access = await source.access(ask: ask);
    if (access != PushAccess.allowed || !ref.mounted) {
      return access;
    }

    final registrations = source.registrations.listen((token) async {
      _token = token;
      _uploaded = false;
      try {
        await ref
            .read(notificationRepositoryProvider)
            .registerDevice(token: token, platform: source.platform, language: language);
        _uploaded = true;
      } on Exception {
        // Tried again when the app comes back to the front.
      }
    });
    ref.onDispose(registrations.cancel);
    await source.register();
    return PushAccess.allowed;
  }

  /// Call before signing out, while the session still works. Best effort: the registration ends right after.
  Future<void> unregister() async {
    final token = _token;
    _token = null;
    if (token == null) {
      return;
    }

    try {
      await ref.read(notificationRepositoryProvider).unregisterDevice(token).timeout(unregisterTimeout);
    } on Exception {
      // Offline or the session ended.
    }
  }
}

final deviceRegistrationProvider = AsyncNotifierProvider<DeviceRegistration, PushAccess>(
  DeviceRegistration.new,
  retry: noRetry,
);
