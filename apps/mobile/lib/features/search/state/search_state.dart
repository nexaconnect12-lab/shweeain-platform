import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/api/api_client.dart';
import '../../../core/map/map_config.dart';
import '../data/search_filter.dart';
import '../data/search_models.dart';
import '../data/search_repository.dart';
import 'recent_searches.dart';

/// Failed requests are retried by the person ("Try again"), never silently in the background.
Duration? noRetry(int retryCount, Object error) => null;

class SearchFilterNotifier extends Notifier<SearchFilter> {
  @override
  SearchFilter build() => const SearchFilter();

  void apply(SearchFilter filter) => state = filter;

  void update(SearchFilter Function(SearchFilter current) change) => state = change(state);
}

final searchFilterProvider = NotifierProvider<SearchFilterNotifier, SearchFilter>(SearchFilterNotifier.new);

@immutable
class SearchResults {
  const SearchResults({
    required this.items,
    required this.nextCursor,
    this.loadingMore = false,
    this.loadMoreFailure,
    this.autoLoad = true,
  });

  final List<SearchResultItem> items;
  final String? nextCursor;
  final bool loadingMore;
  final ApiFailure? loadMoreFailure;

  /// False after a page that added nothing new: the next page then waits for a tap, so a server that keeps answering
  /// with empty or repeated pages cannot make the app send requests on its own (T-42).
  final bool autoLoad;

  bool get hasMore => nextCursor != null;

  SearchResults copyWith({bool? loadingMore, ValueGetter<ApiFailure?>? loadMoreFailure}) => SearchResults(
    items: items,
    nextCursor: nextCursor,
    loadingMore: loadingMore ?? this.loadingMore,
    loadMoreFailure: loadMoreFailure != null ? loadMoreFailure() : this.loadMoreFailure,
    autoLoad: autoLoad,
  );
}

/// Results for the current filter. A new filter starts again from the first page; pages are appended with the
/// cursor. Every retry after a failure is the person's choice (no automatic retries, no automatic reloads).
class SearchResultsNotifier extends AsyncNotifier<SearchResults> {
  /// Changes with every rebuild (new filter, refresh): a page requested before it is dropped when it arrives.
  int _generation = 0;

  @override
  Future<SearchResults> build() async {
    _generation++;
    final filter = ref.watch(searchFilterProvider);
    final page = await ref.watch(searchRepositoryProvider).search(filter);
    if (ref.mounted) {
      unawaited(ref.read(recentSearchesProvider.notifier).record(filter));
    }

    return SearchResults(items: page.items, nextCursor: page.nextCursor);
  }

  Future<void> loadMore() async {
    final current = state.value;
    if (current == null || !current.hasMore || current.loadingMore || state.isLoading) {
      return;
    }

    final generation = _generation;
    bool stillCurrent() => ref.mounted && generation == _generation;
    state = AsyncData(current.copyWith(loadingMore: true, loadMoreFailure: () => null));
    final filter = ref.read(searchFilterProvider);
    try {
      final page = await ref.read(searchRepositoryProvider).search(filter, cursor: current.nextCursor);
      if (!stillCurrent()) {
        return;
      }

      // A result can move between pages while the person scrolls: show each listing once.
      final seen = {for (final item in current.items) item.listingId};
      final added = [
        for (final item in page.items)
          if (seen.add(item.listingId)) item,
      ];
      state = AsyncData(
        SearchResults(
          items: [...current.items, ...added],
          nextCursor: page.nextCursor == current.nextCursor ? null : page.nextCursor,
          autoLoad: added.isNotEmpty,
        ),
      );
    } on Object catch (e) {
      if (!stillCurrent()) {
        return;
      }

      // A stale cursor (the results changed) is shown like any failure; "Search again" starts from page one.
      final failure = e is ApiException ? e.failure : ApiFailure.server;
      state = AsyncData(current.copyWith(loadingMore: false, loadMoreFailure: () => failure));
    }
  }
}

final searchResultsProvider = AsyncNotifierProvider<SearchResultsNotifier, SearchResults>(
  SearchResultsNotifier.new,
  retry: noRetry,
);

/// The newest rooms for the home page, whatever was searched before.
final newestRoomsProvider = FutureProvider<NewestRooms>(
  (ref) => ref.watch(searchRepositoryProvider).newest(),
  retry: noRetry,
);

/// How many listings a draft filter would find ("Show 12 rooms"). Disposed when the filter screen closes.
final searchCountProvider = FutureProvider.autoDispose.family<int, SearchFilter>(
  (ref, filter) => ref.watch(searchRepositoryProvider).count(filter),
  retry: noRetry,
);

/// Station suggestions for what the person typed (at least one character, at most 40).
final stationSuggestionsProvider = FutureProvider.autoDispose.family<List<StationSuggestion>, String>(
  (ref, query) => ref.watch(searchRepositoryProvider).stations(query),
  retry: noRetry,
);

/// Lines change rarely: loaded once while the app runs.
final transitLinesProvider = FutureProvider<List<TransitLine>>(
  (ref) => ref.watch(searchRepositoryProvider).lines(),
  retry: noRetry,
);

/// The stations of each line, by line code and in the order of their numbers. Asked for when a line is first opened.
final stationsByLineProvider = FutureProvider<Map<String, List<StationSuggestion>>>(
  (ref) async => stationsByLine(await ref.watch(searchRepositoryProvider).directory()),
  retry: noRetry,
);

/// Regions and towns change rarely too.
final areasProvider = FutureProvider<List<AreaOption>>(
  (ref) => ref.watch(searchRepositoryProvider).areas(),
  retry: noRetry,
);

/// An ad opened from a link, a notification or a conversation: the results did not bring its nearest station.
final listingCardProvider = FutureProvider.autoDispose.family<SearchResultItem?, String>(
  (ref, id) => ref.watch(searchRepositoryProvider).card(id),
  retry: noRetry,
);

/// The most the server gives at once; a map with more is only crowded.
const _onMap = 50;

/// The rooms of a search for the map, in one part of it or anywhere. The same search again, so it is not counted.
final mapRoomsProvider = FutureProvider.autoDispose.family<SearchResultPage, ({SearchFilter filter, MapArea? area})>(
  (ref, search) =>
      ref.watch(searchRepositoryProvider).search(search.filter, area: search.area, size: _onMap, counted: false),
  retry: noRetry,
);

const _similarShown = 3;

/// Other rooms for somebody who reads an ad. Asked for when that part of the page is reached.
final similarRoomsProvider = FutureProvider.autoDispose
    .family<List<SearchResultItem>, ({String id, SearchFilter filter})>((ref, like) async {
      // One more than shown: the ad itself is among them.
      final page = await ref
          .watch(searchRepositoryProvider)
          .search(like.filter, size: _similarShown + 1, counted: false);
      return page.items.where((item) => item.listingId != like.id).take(_similarShown).toList();
    }, retry: noRetry);

final listingDetailProvider = FutureProvider.autoDispose.family<ListingDetail, String>(
  (ref, id) => ref.watch(searchRepositoryProvider).listing(id),
  retry: noRetry,
);
