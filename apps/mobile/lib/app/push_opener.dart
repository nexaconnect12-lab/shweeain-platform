import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../features/notifications/data/notification_repository.dart';
import '../features/notifications/data/push_registrar.dart';
import '../features/notifications/data/push_target.dart';
import '../features/notifications/state/notification_state.dart';
import 'router.dart';

/// Opens the right screen when a push is tapped, and marks its inbox item read.
final pushOpenerProvider = Provider<void>((ref) {
  final router = ref.watch(routerProvider);
  final taps = ref.watch(pushSourceProvider).opened.listen((data) async {
    router.go(pushTarget(data));
    if (pushInboxItem(data) case final item?) {
      try {
        await ref.read(notificationRepositoryProvider).markRead(item);
        ref.invalidate(unreadCountProvider);
      } on Exception {
        // It stays unread in the inbox.
      }
    }
  });
  ref.onDispose(taps.cancel);
});
