import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api/api_client.dart';
import '../../../core/api/api_error_view.dart';
import '../../../core/design/tokens.dart';
import '../../../core/routing/app_routes.dart';
import '../../../core/widgets/empty_state.dart';
import '../../../core/widgets/listing_card.dart';
import '../../../core/widgets/fit_text.dart';
import '../../../core/widgets/loading.dart';
import '../../../core/widgets/page_scaffold.dart';
import '../../../core/widgets/verification_badge.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../notifications/ui/inbox_page.dart';
import '../../saved/ui/saved_page.dart';
import '../data/search_models.dart';
import '../state/search_state.dart';
import 'search_labels.dart';
import 'search_widgets.dart';

/// The results: the chosen places with a straight-line distance, filters, sort, and the rooms found.
class SearchPage extends ConsumerWidget {
  const SearchPage({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final results = ref.watch(searchResultsProvider);

    // Results are shown only for the current filter: while a new filter loads, the old results disappear.
    final List<Widget> body = switch (results) {
      AsyncValue(isLoading: true) => [const Padding(padding: EdgeInsets.all(Space.xxl), child: Loading())],
      AsyncError(:final error) => [ApiErrorView(error: error, onRetry: () => ref.invalidate(searchResultsProvider))],
      AsyncData(:final value) when value.items.isEmpty => [const _NoResults()],
      AsyncData(:final value) => [
        for (final item in value.items)
          Padding(
            padding: const EdgeInsets.fromLTRB(Space.l, 0, Space.l, Space.m),
            child: ResultCard(item: item, near: ref.watch(searchFilterProvider).near?.code),
          ),
        _ResultsFooter(results: value),
      ],
      _ => const [],
    };

    return PageScaffold(
      appBar: AppBar(
        title: FitText(l10n.searchTitle),
        actions: [
          IconButton(
            onPressed: () => showSaveSearchDialog(context, ref, ref.read(searchFilterProvider)),
            tooltip: l10n.savedSearchDialogTitle,
            icon: const Icon(Icons.bookmark_add_outlined),
          ),
          const InboxBell(),
        ],
      ),
      body: RefreshIndicator(
        onRefresh: () {
          ref.invalidate(searchCountProvider);
          return ref.refresh(searchResultsProvider.future).then((_) {}, onError: (_) {});
        },
        child: ListView(physics: const AlwaysScrollableScrollPhysics(), children: [const _SearchControls(), ...body]),
      ),
    );
  }
}

class _SearchControls extends ConsumerWidget {
  const _SearchControls();

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final language = Localizations.localeOf(context).languageCode;
    final filter = ref.watch(searchFilterProvider);
    final notifier = ref.read(searchFilterProvider.notifier);
    final filterCount = filter.activeFilterCount;
    final count = ref.watch(searchCountProvider(filter)).value;
    // A saved search keeps area numbers only; the names come from the area list.
    final areas = filter.areas.every((a) => a.hasName) ? null : ref.watch(areasProvider).value;

    return Padding(
      padding: const EdgeInsets.fromLTRB(Space.l, Space.s, Space.l, Space.m),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          const PlaceSearchBar(),
          if (filter.hasLocation || filter.keywords != null) ...[
            const SizedBox(height: Space.s),
            Wrap(
              spacing: Space.s,
              runSpacing: Space.s,
              children: [
                if (filter.keywords case final words?)
                  _RemovableChip(
                    label: SearchLabels.quoted(words),
                    onRemove: () => notifier.update((f) => f.copyWith(keywords: () => null)),
                  ),
                if (filter.near case final point?)
                  _RemovableChip(
                    label: l10n.postalNear(point.code),
                    onRemove: () => notifier.update((f) => f.withPoint(null, null)),
                  ),
                for (final line in filter.lines.toList()..sort())
                  _RemovableChip(
                    label: l10n.stationLineLabel(line),
                    onRemove: () => notifier.update((f) => f.copyWith(lines: {...f.lines}..remove(line))),
                  ),
                for (final station in filter.stations)
                  _RemovableChip(
                    label: station.label(language),
                    onRemove: () => notifier.update((f) => f.copyWith(stations: {...f.stations}..remove(station))),
                  ),
                for (final area in filter.areas)
                  _RemovableChip(
                    label: area.hasName
                        ? area.label(language)
                        : areas?.where((a) => a.id == area.id).firstOrNull?.label(language) ?? area.label(language),
                    onRemove: () => notifier.update((f) => f.copyWith(areas: {...f.areas}..remove(area))),
                  ),
              ],
            ),
            if (filter.placeKinds > 1) ...[
              const SizedBox(height: Space.s),
              Text(filter.near == null ? l10n.areaOrStationNote : l10n.placeAnyNote, style: theme.textTheme.bodySmall),
            ],
          ],
          if (filter.hasStations) ...[
            const SizedBox(height: Space.m),
            DistanceChoices(
              note: l10n.searchDistanceNote,
              options: const [...SearchOptions.distances, SearchOptions.anyDistance],
              label: (meters) => SearchLabels.distance(l10n, meters),
              selected: filter.distanceM,
              onSelected: (meters) => notifier.update((f) => f.copyWith(maxDistanceM: () => meters)),
            ),
          ],
          if (filter.near case final point?) ...[
            const SizedBox(height: Space.m),
            PostalDistanceChoices(
              code: point.code,
              selected: filter.nearDistanceM,
              onSelected: (meters) => notifier.update((f) => f.copyWith(nearM: () => meters)),
            ),
          ],
          const SizedBox(height: Space.s),
          // The count is a help, not a need: while it loads or when it fails, nothing stands in its place.
          Wrap(
            spacing: Space.s,
            crossAxisAlignment: WrapCrossAlignment.center,
            children: [
              if (count != null && count > 0)
                Semantics(header: true, child: Text(l10n.searchResultCount(count), style: theme.textTheme.titleMedium)),
              FilledButton.tonalIcon(
                onPressed: () => context.push(AppRoutes.searchFilters),
                icon: const Icon(Icons.tune),
                label: Text(filterCount == 0 ? l10n.searchFilters : l10n.searchFiltersActive(filterCount)),
              ),
              TextButton.icon(
                onPressed: () => _chooseSort(context, ref),
                icon: const Icon(Icons.sort),
                label: Text(SearchLabels.sort(l10n, filter.effectiveSort)),
              ),
              TextButton.icon(
                onPressed: () => context.push(AppRoutes.resultsMap),
                icon: const Icon(Icons.map_outlined),
                label: Text(l10n.mapTitle),
              ),
            ],
          ),
        ],
      ),
    );
  }

  static Future<void> _chooseSort(BuildContext context, WidgetRef ref) async {
    final l10n = AppLocalizations.of(context);
    final filter = ref.read(searchFilterProvider);
    final chosen = await showModalBottomSheet<String>(
      context: context,
      showDragHandle: true,
      useSafeArea: true,
      // As high as its choices: with a seventh one, the last would be out of sight otherwise.
      isScrollControlled: true,
      builder: (sheet) => SafeArea(
        child: ListView(
          shrinkWrap: true,
          children: [
            // "Nearest to the postal code" only stands there when one is chosen.
            for (final sort in SearchOptions.sorts.where((s) => s != 'nearest_point' || filter.near != null))
              Semantics(
                inMutuallyExclusiveGroup: true,
                checked: filter.effectiveSort == sort,
                child: ListTile(
                  title: Text(SearchLabels.sort(l10n, sort)),
                  // The server needs stations for "nearest MRT" and a price basis for price order.
                  subtitle: switch (sort) {
                    'nearest_mrt' when !filter.hasStations => Text(l10n.sortNeedsStation),
                    _ when SearchOptions.priceSorts.contains(sort) && filter.priceBasis == null => Text(
                      l10n.sortNeedsPriceBasis,
                    ),
                    _ => null,
                  },
                  enabled: filter.copyWith(sort: sort).effectiveSort == sort,
                  trailing: filter.effectiveSort == sort ? const Icon(Icons.check) : null,
                  onTap: () => Navigator.of(sheet).pop(sort),
                ),
              ),
          ],
        ),
      ),
    );
    if (chosen != null) {
      ref.read(searchFilterProvider.notifier).update((f) => f.copyWith(sort: chosen));
    }
  }
}

class _RemovableChip extends StatelessWidget {
  const _RemovableChip({required this.label, required this.onRemove});

  final String label;
  final VoidCallback onRemove;

  @override
  Widget build(BuildContext context) => InputChip(
    label: Text(label),
    onDeleted: onRemove,
    deleteButtonTooltipMessage: AppLocalizations.of(context).searchRemoveLocation(label),
  );
}

class _NoResults extends ConsumerWidget {
  const _NoResults();

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final filter = ref.watch(searchFilterProvider);
    return EmptyState(
      icon: Icons.search_off,
      title: l10n.searchEmptyTitle,
      message: l10n.searchEmptyMessage,
      action: filter.activeFilterCount == 0
          ? null
          : OutlinedButton(
              onPressed: () => ref.read(searchFilterProvider.notifier).update((f) => f.clearedFilters()),
              child: Text(l10n.searchClearFilters),
            ),
    );
  }
}

class _ResultsFooter extends ConsumerWidget {
  const _ResultsFooter({required this.results});

  final SearchResults results;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final failure = results.loadMoreFailure;
    if (failure != null) {
      // The results changed under the cursor: only a new search from the first page helps.
      final stale = failure == ApiFailure.staleCursor;
      return Padding(
        padding: const EdgeInsets.all(Space.l),
        child: Column(
          children: [
            Text(stale ? l10n.resultsChanged : l10n.loadMoreFailed, textAlign: TextAlign.center),
            TextButton(
              onPressed: () =>
                  stale ? ref.invalidate(searchResultsProvider) : ref.read(searchResultsProvider.notifier).loadMore(),
              child: Text(stale ? l10n.searchAgain : l10n.tryAgain),
            ),
          ],
        ),
      );
    }

    if (results.hasMore && !results.autoLoad && !results.loadingMore) {
      return Padding(
        padding: const EdgeInsets.all(Space.l),
        child: Center(
          child: TextButton(
            onPressed: () => ref.read(searchResultsProvider.notifier).loadMore(),
            child: Text(l10n.loadMoreButton),
          ),
        ),
      );
    }

    if (results.hasMore) {
      // Reaching the end of the list loads the next page.
      if (!results.loadingMore) {
        WidgetsBinding.instance.addPostFrameCallback((_) {
          if (context.mounted) {
            ref.read(searchResultsProvider.notifier).loadMore();
          }
        });
      }

      return const Padding(padding: EdgeInsets.all(Space.l), child: Loading());
    }

    return Padding(
      padding: const EdgeInsets.all(Space.xl),
      child: Text(
        l10n.resultsEnd,
        textAlign: TextAlign.center,
        style: theme.textTheme.bodySmall?.copyWith(color: theme.colorScheme.onSurfaceVariant),
      ),
    );
  }
}

/// One result as a [ListingCard]; opens the listing in the Search tab.
class ResultCard extends StatelessWidget {
  const ResultCard({super.key, required this.item, this.near});

  final SearchResultItem item;

  /// The searched postal code, for the distance from it.
  final String? near;

  static ListingCardData cardData(SearchResultItem item, AppLocalizations l10n, String language, {String? near}) {
    final separator = language == 'my' ? '\u104A ' : ', ';
    final roomTypes = [for (final type in item.roomTypes) ?SearchLabels.roomType(l10n, type)];
    final station = item.nearestStation;
    return ListingCardData(
      title: item.title.resolve(language) ?? l10n.detailUntitled,
      coverPhotoId: item.coverPhotoId,
      photoIds: item.photoIds,
      photoCount: item.photoCount,
      priceAmount: item.price.amount,
      priceBasis: item.basis,
      currency: item.price.currency,
      roomType: roomTypes.isEmpty ? null : roomTypes.join(separator),
      arrangement: SearchLabels.arrangement(l10n, item.arrangement),
      forGender: SearchLabels.genderOnly(l10n, item.forGender),
      stationName: station?.name.resolve(language),
      stationMeters: station?.distanceM,
      pointDistance: near != null && item.pointMeters != null
          ? SearchLabels.fromPostalCode(l10n, item.pointMeters!, near)
          : null,
      stationCodes: station?.codes ?? const [],
      stationColours: station?.colours ?? const [],
      availableFrom: item.availableFrom,
      listedAt: item.listedAt,
      leaseTermsStated: item.leaseTermsStated,
      verifications: [if (item.contactVerified) VerificationKind.contact],
    );
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final language = Localizations.localeOf(context).languageCode;
    return ListingCard(
      data: cardData(item, l10n, language, near: near),
      onTap: () => context.push(AppRoutes.listing(item.listingId), extra: item),
      action: SaveRoomButton(listingId: item.listingId, onPhoto: true),
    );
  }
}
