import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../data/recent_search_store.dart';
import '../data/search_filter.dart';

/// The last searches, newest first ("Continue your search"). One entry for each choice of place, so changing the price
/// or the distance updates the entry instead of adding one. Signing out removes them (AppShell): the next person on
/// this phone does not see them.
class RecentSearchesNotifier extends AsyncNotifier<List<SearchFilter>> {
  static const max = 5;

  @override
  Future<List<SearchFilter>> build() {
    return ref.watch(recentSearchStoreProvider).read();
  }

  /// A search with nothing chosen is not worth coming back to.
  Future<void> record(SearchFilter filter) async {
    if (!filter.hasLocation && filter.activeFilterCount == 0) {
      return;
    }

    final current = await future;
    if (ref.mounted) {
      await _keep([filter, ...current.where((f) => !_samePlace(f, filter))].take(max).toList());
    }
  }

  Future<void> clear() => _keep(const []);

  Future<void> _keep(List<SearchFilter> searches) {
    state = AsyncData(searches);
    return ref.read(recentSearchStoreProvider).write(searches);
  }

  static bool _samePlace(SearchFilter a, SearchFilter b) =>
      setEquals(a.stations, b.stations) &&
      setEquals(a.lines, b.lines) &&
      setEquals(a.areas, b.areas) &&
      a.near == b.near;
}

final recentSearchesProvider = AsyncNotifierProvider<RecentSearchesNotifier, List<SearchFilter>>(
  RecentSearchesNotifier.new,
);
