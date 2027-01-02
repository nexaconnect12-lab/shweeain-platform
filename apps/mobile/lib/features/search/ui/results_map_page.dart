import 'dart:math' as math;

import 'package:flutter_map/flutter_map.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:latlong2/latlong.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api/api_error_view.dart';
import '../../../core/design/tokens.dart';
import '../../../core/design/typography.dart';
import '../../../core/format/formatters.dart';
import '../../../core/map/base_map.dart';
import '../../../core/map/map_config.dart';
import '../../../core/routing/app_routes.dart';
import '../../../core/widgets/fit_text.dart';
import '../../../core/widgets/listing_photo.dart';
import '../../../core/widgets/page_scaffold.dart';
import '../../../core/widgets/price_label.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../data/search_filter.dart';
import '../data/search_models.dart';
import '../state/search_state.dart';
import 'search_page.dart';

/// The rooms of the present search on a map, each with its price, close ones together. They stand roughly where they
/// are: the server never says where exactly (T-23).
class ResultsMapPage extends ConsumerStatefulWidget {
  const ResultsMapPage({super.key});

  @override
  ConsumerState<ResultsMapPage> createState() => _ResultsMapPageState();
}

class _ResultsMapPageState extends ConsumerState<ResultsMapPage> {
  final _map = MapController();
  bool _ready = false;
  bool _moved = false;

  /// Null until "Search this area" is tapped: first the best rooms of the search, wherever they are.
  MapArea? _area;
  SearchFilter? _filter;

  /// The room whose card stands at the bottom.
  SearchResultItem? _chosen;

  /// Stays while the next rooms load.
  SearchResultPage? _shown;

  @override
  void dispose() {
    _map.dispose();
    super.dispose();
  }

  void _fit(List<SearchResultItem> items) {
    final points = [for (final item in items) ?item.area];
    if (_ready && points.isNotEmpty) {
      _map.fitCamera(_around(points, 16));
    }
  }

  CameraFit _around(List<LatLng> points, double maxZoom) {
    const side = Space.xxxl + Space.l;
    return CameraFit.coordinates(
      coordinates: points,
      // Below, room for the card of an icon.
      padding: EdgeInsets.fromLTRB(
        side,
        side,
        side,
        math.min(_RoomCard.room, _map.camera.nonRotatedSize.height * 0.35),
      ),
      maxZoom: maxZoom,
    );
  }

  void _searchHere() => setState(() {
    _area = MapArea.of(_map.camera.visibleBounds);
    _moved = false;
    _chosen = null;
  });

  void _open(List<SearchResultItem> group) {
    final icon = _Pins.iconSize(context);
    if (group case [final item]) {
      setState(() => _chosen = item);
      // Not behind its own card, and whole: held sideways there is little room above the card.
      final camera = _map.camera;
      final size = camera.nonRotatedSize;
      final top = icon.height / 2 + Space.xs;
      final at = camera.latLngToScreenOffset(item.area!).dy;
      final wanted = at.clamp(top, math.max(top, size.height - _RoomCard.room));
      if (at != wanted) {
        _map.move(camera.screenOffsetToLatLng(size.center(Offset(0, at - wanted))), camera.zoom);
      }

      return;
    }

    if (_chosen != null) {
      setState(() => _chosen = null);
    }

    // Nearer only when that pulls them apart: a tap that changes nothing would look like a fault.
    final nearer = _around([for (final item in group) item.area!], MapConfig.maxZoom);
    if (groupForMap(group, _Pins.step(nearer.fit(_map.camera).zoom), icon).length > 1) {
      _map.fitCamera(nearer);
      return;
    }

    showModalBottomSheet<void>(
      context: context,
      showDragHandle: true,
      isScrollControlled: true,
      useSafeArea: true,
      builder: (sheet) => ConstrainedBox(
        constraints: BoxConstraints(maxHeight: MediaQuery.sizeOf(sheet).height * 0.7),
        child: ListView.separated(
          shrinkWrap: true,
          padding: const EdgeInsets.fromLTRB(Space.l, 0, Space.l, Space.l),
          itemCount: group.length,
          separatorBuilder: (_, _) => const SizedBox(height: Space.m),
          itemBuilder: (_, i) => ResultCard(item: group[i]),
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final filter = ref.watch(searchFilterProvider);
    if (filter != _filter) {
      // Other filters: again the best rooms, wherever they are.
      _filter = filter;
      _area = null;
      _moved = false;
      _chosen = null;
    }

    final search = (filter: filter, area: _area);
    ref.listen(mapRoomsProvider(search), (_, next) {
      if (next case AsyncData(:final value) when search.area == null) {
        _fit(value.items);
      }
    });
    final result = ref.watch(mapRoomsProvider(search));
    if (result case AsyncData(:final value)) {
      _shown = value;
    }

    final shown = _shown;
    final rooms = [...?shown?.items.where((item) => item.area != null)];
    final without = (shown?.items.length ?? 0) - rooms.length;
    final notes = [
      if (shown != null && shown.items.isEmpty) l10n.mapEmpty else l10n.mapRoughNote,
      if (shown?.nextCursor != null) l10n.mapNotAll(shown!.items.length),
      if (without > 0) l10n.mapWithoutPlace(without),
    ];
    return PageScaffold(
      appBar: AppBar(
        title: FitText(l10n.mapTitle),
        actions: [
          IconButton(
            onPressed: () => context.push(AppRoutes.searchFilters),
            tooltip: l10n.searchFilters,
            icon: const Icon(Icons.tune),
          ),
        ],
      ),
      body: Column(
        children: [
          Expanded(
            child: Stack(
              fit: StackFit.expand,
              children: [
                BaseMap(
                  label: l10n.mapTitle,
                  controller: _map,
                  pictures: shown != null || result.hasError || _moved,
                  onReady: () {
                    _ready = true;
                    if (_shown case final page?) {
                      _fit(page.items);
                    }
                  },
                  onMoved: () {
                    if (!_moved) {
                      setState(() => _moved = true);
                    }
                  },
                  onTap: () {
                    if (_chosen != null) {
                      setState(() => _chosen = null);
                    }
                  },
                  layers: [_Pins(items: rooms, chosen: _chosen?.listingId, onTap: _open)],
                ),
                if (_chosen case final item?)
                  Align(
                    alignment: Alignment.bottomCenter,
                    child: Padding(
                      // The notice of the map's maker stays in sight.
                      padding: const EdgeInsets.fromLTRB(Space.m, 0, Space.m, Space.xxl),
                      child: _RoomCard(item: item, onClose: () => setState(() => _chosen = null)),
                    ),
                  ),
                Align(
                  alignment: Alignment.topCenter,
                  child: Padding(
                    padding: const EdgeInsets.all(Space.m),
                    child: switch (result) {
                      AsyncValue(isLoading: true) => const Card(
                        child: Padding(
                          padding: EdgeInsets.all(Space.s),
                          child: SizedBox.square(dimension: Sizes.iconM, child: CircularProgressIndicator()),
                        ),
                      ),
                      AsyncError(:final error) => Card(
                        child: SingleChildScrollView(
                          child: ApiErrorView(error: error, onRetry: () => ref.invalidate(mapRoomsProvider(search))),
                        ),
                      ),
                      _ when _moved => FilledButton.icon(
                        onPressed: _searchHere,
                        icon: const Icon(Icons.search),
                        label: Text(l10n.mapSearchHere),
                      ),
                      _ => null,
                    },
                  ),
                ),
              ],
            ),
          ),
          if (!result.hasError)
            ConstrainedBox(
              constraints: BoxConstraints(maxHeight: MediaQuery.sizeOf(context).height * 0.25),
              child: SingleChildScrollView(
                padding: const EdgeInsets.symmetric(horizontal: Space.l, vertical: Space.s),
                child: SizedBox(
                  width: double.infinity,
                  child: Semantics(
                    // Said again when other rooms have come, with how many.
                    liveRegion: true,
                    child: Text(
                      notes.join(' '),
                      semanticsLabel: [if (rooms.isNotEmpty) l10n.searchResultCount(rooms.length), ...notes].join('. '),
                      style: Theme.of(context).textTheme.bodySmall,
                    ),
                  ),
                ),
              ),
            ),
        ],
      ),
    );
  }
}

/// Puts rooms whose icons would cover each other together, best rooms first.
List<List<SearchResultItem>> groupForMap(List<SearchResultItem> items, double zoom, Size icon) {
  const crs = Epsg3857();
  final groups = <(Offset, List<SearchResultItem>)>[];
  for (final item in items) {
    final at = crs.latLngToOffset(item.area!, zoom);
    final near = groups.where((g) => (g.$1.dx - at.dx).abs() < icon.width && (g.$1.dy - at.dy).abs() < icon.height);
    if (near.isEmpty) {
      groups.add((at, [item]));
    } else {
      near.first.$2.add(item);
    }
  }

  return [for (final group in groups) group.$2];
}

class _Pins extends StatelessWidget {
  const _Pins({required this.items, required this.chosen, required this.onTap});

  final List<SearchResultItem> items;
  final String? chosen;
  final void Function(List<SearchResultItem> group) onTap;

  static Size iconSize(BuildContext context) {
    final scale = math.min(MediaQuery.textScalerOf(context).scale(1), 1.5);
    return Size(88 * scale, math.max(Sizes.minTouchTarget, 44 * scale));
  }

  /// In steps, so that icons do not jump between groups with every movement of two fingers.
  static double step(double zoom) => (zoom * 2).floor() / 2;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final colours = Theme.of(context).colorScheme;
    final text = Theme.of(context).textTheme;
    final size = iconSize(context);
    final zoom = step(MapCamera.of(context).zoom);
    return MarkerLayer(
      markers: [
        for (final group in groupForMap(items, zoom, size))
          Marker(
            key: ValueKey(group.first.listingId),
            point: group.first.area!,
            width: size.width,
            height: size.height,
            child: _Pin(
              chosen: group.length == 1 && group.single.listingId == chosen,
              label: group.length == 1
                  ? l10n.priceSemantics(_price(group.single), group.single.basis.label(l10n))
                  : l10n.searchResultCount(group.length),
              colour: group.length > 1
                  ? colours.secondaryContainer
                  : group.single.listingId == chosen
                  ? colours.tertiary
                  : colours.primary,
              onTap: () => onTap(group),
              child: DefaultTextStyle(
                style: withWeight(
                  text.labelLarge!,
                  FontWeight.w700,
                ).copyWith(color: group.length == 1 ? colours.onPrimary : colours.onSecondaryContainer),
                child: group.length == 1
                    ? Column(
                        mainAxisSize: MainAxisSize.min,
                        children: [
                          Text(_price(group.single)),
                          // A price never stands without what it is for.
                          Text(
                            group.single.basis.label(l10n),
                            style: text.labelSmall?.copyWith(color: colours.onPrimary),
                          ),
                        ],
                      )
                    : Text(l10n.searchResultCount(group.length)),
              ),
            ),
          ),
      ],
    );
  }

  static String _price(SearchResultItem item) => Formatters.money(item.price.amount, currency: item.price.currency);
}

class _Pin extends StatelessWidget {
  const _Pin({
    required this.label,
    required this.chosen,
    required this.colour,
    required this.onTap,
    required this.child,
  });

  final bool chosen;
  final String label;
  final Color colour;
  final VoidCallback onTap;
  final Widget child;

  @override
  Widget build(BuildContext context) => Semantics(
    button: true,
    selected: chosen,
    label: label,
    excludeSemantics: true,
    onTap: onTap,
    child: Material(
      color: colour,
      elevation: 2,
      shape: RoundedRectangleBorder(
        borderRadius: BorderRadius.circular(Radii.m),
        side: BorderSide(color: Theme.of(context).colorScheme.surface, width: 1.5),
      ),
      clipBehavior: Clip.antiAlias,
      child: InkWell(
        onTap: onTap,
        child: Center(
          child: Padding(
            padding: const EdgeInsets.symmetric(horizontal: Space.xs),
            child: FittedBox(fit: BoxFit.scaleDown, child: child),
          ),
        ),
      ),
    ),
  );
}

/// The room of a tapped icon, small enough to leave the map in sight; a tap opens the ad.
class _RoomCard extends StatelessWidget {
  const _RoomCard({required this.item, required this.onClose});

  /// The height kept free of the chosen icon.
  static const room = 200.0;

  final SearchResultItem item;
  final VoidCallback onClose;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final text = Theme.of(context).textTheme;
    final data = ResultCard.cardData(item, l10n, Localizations.localeOf(context).languageCode);
    return ConstrainedBox(
      constraints: const BoxConstraints(maxWidth: 520),
      child: Card(
        margin: EdgeInsets.zero,
        elevation: 4,
        clipBehavior: Clip.antiAlias,
        child: Row(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Expanded(
              child: Semantics(
                button: true,
                // Its icon was tapped elsewhere on the map: a screen reader says what has appeared.
                liveRegion: true,
                child: InkWell(
                  onTap: () => context.push(AppRoutes.listing(item.listingId), extra: item),
                  child: Padding(
                    padding: const EdgeInsets.all(Space.m),
                    child: Row(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        ClipRRect(
                          borderRadius: BorderRadius.circular(Radii.s),
                          child: SizedBox.square(
                            dimension: 88,
                            child: switch (data.coverPhotoId) {
                              final id? => ListingPhoto(id: id, size: PhotoSize.thumb),
                              null => const NoPhoto(),
                            },
                          ),
                        ),
                        const SizedBox(width: Space.m),
                        Expanded(
                          child: Column(
                            mainAxisSize: MainAxisSize.min,
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              PriceLabel(amount: data.priceAmount, basis: data.priceBasis, currency: data.currency),
                              Text(data.title, maxLines: 2, overflow: TextOverflow.ellipsis, style: text.bodyMedium),
                              if (data.stationName case final station?)
                                Text(
                                  l10n.nearestStation(station),
                                  maxLines: 2,
                                  overflow: TextOverflow.ellipsis,
                                  style: text.bodySmall,
                                ),
                            ],
                          ),
                        ),
                      ],
                    ),
                  ),
                ),
              ),
            ),
            IconButton(
              onPressed: onClose,
              tooltip: MaterialLocalizations.of(context).closeButtonTooltip,
              icon: const Icon(Icons.close),
            ),
          ],
        ),
      ),
    );
  }
}
