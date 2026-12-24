import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/auth/auth_controller.dart';
import '../data/wanted_models.dart';
import '../data/wanted_repository.dart';

/// Active lifestyle options (reference data; not personal).
final lifestyleOptionsProvider = FutureProvider<List<LifestyleOption>>(
  (ref) => ref.watch(wantedRepositoryProvider).lifestyleOptions(),
);

/// The kinds the browse list shows; empty means all.
class WantedKindsNotifier extends Notifier<Set<WantedKind>> {
  @override
  Set<WantedKind> build() => const {};

  void toggle(WantedKind kind) => state = state.contains(kind) ? ({...state}..remove(kind)) : {...state, kind};
}

final wantedKindsProvider = NotifierProvider<WantedKindsNotifier, Set<WantedKind>>(WantedKindsNotifier.new);

/// Requests of others, freshest first, loaded a page at a time. Signed-in users only.
class WantedBrowseState {
  const WantedBrowseState({this.items = const [], this.nextCursor, this.loadingMore = false});

  final List<WantedAd> items;
  final String? nextCursor;
  final bool loadingMore;

  bool get hasMore => nextCursor != null;
}

class WantedBrowseNotifier extends AsyncNotifier<WantedBrowseState> {
  @override
  Future<WantedBrowseState> build() async {
    final signedIn = ref.watch(authControllerProvider.select((s) => s.signedIn));
    if (!signedIn) {
      return const WantedBrowseState();
    }

    final page = await ref.watch(wantedRepositoryProvider).browse(kinds: ref.watch(wantedKindsProvider));
    return WantedBrowseState(items: page.items, nextCursor: page.nextCursor);
  }

  Future<void> loadMore() async {
    final current = state.value;
    if (current == null || !current.hasMore || current.loadingMore) {
      return;
    }

    final loading = WantedBrowseState(items: current.items, nextCursor: current.nextCursor, loadingMore: true);
    state = AsyncData(loading);
    try {
      final page = await ref
          .read(wantedRepositoryProvider)
          .browse(kinds: ref.read(wantedKindsProvider), cursor: current.nextCursor);
      // The filter changed (or the list reloaded) meanwhile: this page belongs to the old list (code review M3).
      if (!identical(state.value, loading)) {
        return;
      }

      final seen = {for (final ad in current.items) ad.id};
      state = AsyncData(
        WantedBrowseState(
          items: [...current.items, ...page.items.where((a) => !seen.contains(a.id))],
          nextCursor: page.nextCursor,
        ),
      );
    } on Exception {
      if (identical(state.value, loading)) {
        state = AsyncData(WantedBrowseState(items: current.items, nextCursor: current.nextCursor));
      }
      rethrow;
    }
  }
}

final wantedBrowseProvider = AsyncNotifierProvider<WantedBrowseNotifier, WantedBrowseState>(WantedBrowseNotifier.new);

final wantedAdProvider = FutureProvider.autoDispose.family<WantedAd, String>(
  (ref, id) => ref.watch(wantedRepositoryProvider).load(id),
);

/// The signed-in user's own requests; empty when signed out.
final myWantedProvider = FutureProvider.autoDispose<List<MyWantedAd>>((ref) async {
  final signedIn = ref.watch(authControllerProvider.select((s) => s.signedIn));
  return signedIn ? ref.watch(wantedRepositoryProvider).mine() : const [];
});

final myWantedAdProvider = FutureProvider.autoDispose.family<MyWantedAd, String>(
  (ref, id) => ref.watch(wantedRepositoryProvider).loadMine(id),
);

/// Requests one of the advertiser's live listings fits (FR-WNT-02).
final matchingRequestsProvider = FutureProvider.autoDispose.family<List<WantedAd>, String>(
  (ref, listingId) => ref.watch(wantedRepositoryProvider).matching(listingId),
);

/// Reloads everything shown about [id] after a change.
void refreshMyWanted(WidgetRef ref, String id) {
  ref
    ..invalidate(myWantedProvider)
    ..invalidate(myWantedAdProvider(id))
    ..invalidate(wantedBrowseProvider);
}
