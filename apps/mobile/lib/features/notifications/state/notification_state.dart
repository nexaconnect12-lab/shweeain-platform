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
  }) async {
    final updated = await ref
        .read(notificationRepositoryProvider)
        .changePreferences(
          pushEnabled: pushEnabled,
          savedSearchAlerts: savedSearchAlerts,
          wantedAlerts: wantedAlerts,
          expiryReminders: expiryReminders,
          messages: messages,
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

/// Registers this install for pushes while signed in, in the app's language. A no-op until push is set up (K-122).
final deviceRegistrationProvider = FutureProvider<void>((ref) async {
  final signedIn = ref.watch(authControllerProvider.select((auth) => auth.signedIn));
  if (!signedIn) {
    return;
  }

  final source = ref.watch(pushTokenSourceProvider);
  final token = await source.token();
  if (token == null) {
    return;
  }

  // Pushes follow the app's language; with the system setting, the phone's.
  final language = ref.watch(appSettingsProvider.select((settings) => settings.language));
  await ref
      .read(notificationRepositoryProvider)
      .registerDevice(token: token, platform: source.platform, language: language);
}, retry: noRetry);
