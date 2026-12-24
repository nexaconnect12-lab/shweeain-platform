import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/api/api_client.dart';
import '../../../core/auth/auth_controller.dart';
import '../../search/data/search_filter.dart';
import '../../search/state/search_state.dart';
import '../data/saved_models.dart';
import '../data/saved_repository.dart';

/// IDs of the person's saved rooms, for the heart on listings. Empty when signed out. A change shows at once and is
/// undone if the server refuses it.
class SavedIdsNotifier extends AsyncNotifier<Set<String>> {
  @override
  Future<Set<String>> build() async {
    final signedIn = ref.watch(authControllerProvider.select((auth) => auth.signedIn));
    return signedIn ? ref.watch(savedRepositoryProvider).savedIds() : const <String>{};
  }

  /// Saves or removes [listingId] (the heart); rethrows the failure after restoring the previous state.
  Future<void> toggle(String listingId) =>
      setSaved(listingId, saved: !(state.value ?? const <String>{}).contains(listingId));

  /// Saves or removes [listingId] whatever the heart shows (the server's answer is idempotent).
  Future<void> setSaved(String listingId, {required bool saved}) async {
    final current = state.value ?? const <String>{};
    final saving = saved;
    state = AsyncData(saving ? {...current, listingId} : ({...current}..remove(listingId)));
    try {
      final repository = ref.read(savedRepositoryProvider);
      await (saving ? repository.save(listingId) : repository.remove(listingId));
      ref.invalidate(savedRoomsProvider);
    } on Object {
      if (ref.mounted) {
        state = AsyncData(current);
      }

      rethrow;
    }
  }
}

final savedIdsProvider = AsyncNotifierProvider<SavedIdsNotifier, Set<String>>(SavedIdsNotifier.new, retry: noRetry);

/// The saved rooms, newest first, a page at a time.
class SavedRoomsNotifier extends AsyncNotifier<SavedRoomPage> {
  bool _loadingMore = false;

  @override
  Future<SavedRoomPage> build() {
    // Per account: rebuilt when someone signs out or in, so one person's data is never shown to the next.
    ref.watch(authControllerProvider.select((auth) => auth.signedIn));
    return ref.watch(savedRepositoryProvider).rooms();
  }

  Future<void> loadMore() async {
    final current = state.value;
    if (current?.nextCursor == null || _loadingMore) {
      return;
    }

    _loadingMore = true;
    try {
      final next = await ref.read(savedRepositoryProvider).rooms(cursor: current!.nextCursor);
      if (ref.mounted) {
        final seen = {for (final room in current.items) room.listingId};
        state = AsyncData(
          SavedRoomPage(
            items: [
              ...current.items,
              for (final room in next.items)
                if (seen.add(room.listingId)) room,
            ],
            nextCursor: next.nextCursor == current.nextCursor ? null : next.nextCursor,
          ),
        );
      }
    } finally {
      _loadingMore = false;
    }
  }
}

final savedRoomsProvider = AsyncNotifierProvider.autoDispose<SavedRoomsNotifier, SavedRoomPage>(
  SavedRoomsNotifier.new,
  retry: noRetry,
);

/// The saved searches and their alert settings.
class SavedSearchesNotifier extends AsyncNotifier<List<SavedSearch>> {
  @override
  Future<List<SavedSearch>> build() async {
    final signedIn = ref.watch(authControllerProvider.select((auth) => auth.signedIn));
    // Per account: rebuilt on sign-out and sign-in, so one person's searches are never shown to the next.
    return signedIn ? ref.watch(savedRepositoryProvider).searches() : const <SavedSearch>[];
  }

  Future<SavedSearch> add(String name, SearchFilter filter, AlertFrequency frequency) async {
    final added = await ref.read(savedRepositoryProvider).addSearch(name, filter, frequency);
    final list = state.value;
    if (ref.mounted && list != null) {
      state = AsyncData([...list, added]);
    }

    return added;
  }

  Future<void> change(String id, {String? name, AlertFrequency? frequency, bool? alertsEnabled}) async {
    final updated = await ref
        .read(savedRepositoryProvider)
        .updateSearch(id, name: name, frequency: frequency, alertsEnabled: alertsEnabled);
    final list = state.value;
    if (ref.mounted && list != null) {
      state = AsyncData([for (final s in list) s.id == id ? updated : s]);
    }
  }

  Future<void> remove(String id) async {
    await ref.read(savedRepositoryProvider).removeSearch(id);
    final list = state.value;
    if (ref.mounted && list != null) {
      state = AsyncData([
        for (final s in list)
          if (s.id != id) s,
      ]);
    }
  }
}

final savedSearchesProvider = AsyncNotifierProvider<SavedSearchesNotifier, List<SavedSearch>>(
  SavedSearchesNotifier.new,
  retry: noRetry,
);

/// The server's answer when a limit is reached (saved rooms or searches).
bool isLimitReached(Object error) =>
    error is ApiException &&
    (error.code == 'search.saved_listings_limit' || error.code == 'search.saved_searches_limit');
