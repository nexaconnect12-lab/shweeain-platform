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
import '../../../core/widgets/listing_photo.dart';
import '../../../core/widgets/price_label.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../data/search_filter.dart';
import '../data/search_models.dart';
import '../state/search_state.dart';
import 'search_page.dart';

/// Rooms on a map, each with its price, close ones together; a tap on one shows its card. They stand roughly where they
/// are: the server never says where exactly (T-23).
class RoomsMap extends ConsumerStatefulWidget {
  const RoomsMap({
    super.key,
    required this.label,
    required this.filter,
    required this.notes,
    this.around,
    this.ad,
    this.below = const [],
    this.errorText,
  });

  /// What a screen reader says of the map.
  final String label;
  final SearchFilter filter;

  /// The sentences below the map, for the rooms that came and how many of them have a place. None: no space for them.
  final List<String> Function(SearchResultPage? shown, int onMap, {required bool failed}) notes;

  /// Where the map stands at first, and the rooms are looked for. Without it the map goes to the best rooms.
  final CameraFit? around;

  /// The ad this map belongs to: highlighted when it has a place, and never among the others.
  final SearchResultItem? ad;

  /// What else the map shows, below the prices.
  final List<Widget> below;

  /// For a map that is of use without the rooms: one sentence instead of a large notice.
  final String? errorText;

  @override
  ConsumerState<RoomsMap> createState() => _RoomsMapState();
}

class _RoomsMapState extends ConsumerState<RoomsMap> {
  final _map = MapController();
  bool _ready = false;
  bool _moved = false;

  /// Changes when the phone is turned. The height alone also changes with the sentences below the map.
  double? _width;

  /// Null while the rooms may be anywhere, or until a map that stands around a place knows its edges.
  MapArea? _area;

  /// A person has chosen the part of the map, by the button or by opening a group: it stays there.
  bool _searched = false;

  /// The room whose card stands at the bottom.
  SearchResultItem? _chosen;

  /// Stays while the next rooms load.
  SearchResultPage? _shown;

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    final width = MediaQuery.sizeOf(context).width;
    if (_width != null && _width != width) {
      WidgetsBinding.instance.addPostFrameCallback((_) => _turned());
    }

    _width = width;
  }

  /// Another part of the map is in sight: its rooms too, unless a person has moved the map and decides by the button.
  void _turned() {
    if (!mounted || !_ready || _moved || _area == null) {
      return;
    }

    if (_chosen case final item?) {
      _keepInSight(item);
    } else if (widget.around case final around? when !_searched) {
      _map.fitCamera(around);
    }

    setState(() => _area = MapArea.of(_map.camera.visibleBounds));
  }

  @override
  void didUpdateWidget(RoomsMap old) {
    super.didUpdateWidget(old);
    if (old.filter != widget.filter) {
      // Other filters: again the best rooms, wherever they are.
      _area = null;
      _moved = false;
      _chosen = null;
    }
  }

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
    _searched = true;
    _area = MapArea.of(_map.camera.visibleBounds);
    _moved = false;
    _chosen = null;
  });

  /// Not behind its own card, and whole: held sideways there is little room above the card.
  void _keepInSight(SearchResultItem item) {
    final camera = _map.camera;
    final size = camera.nonRotatedSize;
    final icon = _Pins.iconSize(context);
    final top = icon.height / 2 + Space.xs;
    final side = icon.width / 2 + Space.xs;
    final at = camera.latLngToScreenOffset(item.area!);
    final wanted = Offset(
      at.dx.clamp(side, math.max(side, size.width - side)),
      at.dy.clamp(top, math.max(top, size.height - _RoomCard.room)),
    );
    if (at != wanted) {
      _map.move(camera.screenOffsetToLatLng(size.center(at - wanted)), camera.zoom);
    }
  }

  void _open(List<SearchResultItem> group) {
    final icon = _Pins.iconSize(context);
    if (group case [final item]) {
      setState(() => _chosen = item);
      _keepInSight(item);
      return;
    }

    if (_chosen != null) {
      setState(() => _chosen = null);
    }

    // Nearer only when that pulls them apart: a tap that changes nothing would look like a fault.
    final ad = widget.ad?.area;
    final beside = ad != null && besideAd(group, ad, _Pins.step(_map.camera.zoom), icon).isNotEmpty;
    final nearer = _around([for (final item in group) item.area!, if (beside) ad], MapConfig.maxZoom);
    final zoom = _Pins.step(nearer.fit(_map.camera).zoom);
    final near = ad == null ? const <SearchResultItem>[] : besideAd(group, ad, zoom, icon);
    final others = [...group.where((item) => !near.contains(item))];
    if (groupForMap(others, zoom, icon).length + (near.isEmpty ? 0 : 1) > 1) {
      _searched = true;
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
    final search = (filter: widget.filter, area: _area);
    final AsyncValue<SearchResultPage> result;
    if (widget.around != null && _area == null) {
      result = const AsyncLoading();
    } else {
      ref.listen(mapRoomsProvider(search), (_, next) {
        if (next case AsyncData(:final value) when search.area == null) {
          _fit(value.items);
        }
      });
      result = ref.watch(mapRoomsProvider(search));
    }

    if (result case AsyncData(:final value)) {
      _shown = value;
    }

    final shown = _shown;
    final rooms = [...?shown?.items.where((item) => item.area != null && item.listingId != widget.ad?.listingId)];
    final notes = widget.notes(shown, rooms.length, failed: result.hasError && !result.isLoading);
    void again() => ref.invalidate(mapRoomsProvider(search));
    return Column(
      children: [
        Expanded(
          child: Stack(
            fit: StackFit.expand,
            children: [
              BaseMap(
                label: widget.label,
                controller: _map,
                fit: widget.around,
                pictures: widget.around != null || shown != null || result.hasError || _moved,
                onReady: () {
                  _ready = true;
                  if (widget.around case final around?) {
                    // The map says it is ready before it goes to its place; without this the whole country is searched.
                    _map.fitCamera(around);
                    setState(() => _area = MapArea.of(_map.camera.visibleBounds));
                  } else if (_shown case final page?) {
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
                layers: [
                  ...widget.below,
                  _Pins(items: rooms, ad: widget.ad, chosen: _chosen?.listingId, onTap: _open),
                ],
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
                    AsyncError(:final error) => switch (widget.errorText) {
                      null => Card(
                        child: SingleChildScrollView(
                          child: ApiErrorView(error: error, onRetry: again),
                        ),
                      ),
                      // Small: what the map shows by itself stays in sight.
                      final said => Card(
                        child: Padding(
                          padding: const EdgeInsets.fromLTRB(Space.m, Space.xs, Space.xs, Space.xs),
                          child: Row(
                            mainAxisSize: MainAxisSize.min,
                            children: [
                              Flexible(child: Semantics(liveRegion: true, child: Text(said))),
                              TextButton(onPressed: again, child: Text(l10n.tryAgain)),
                            ],
                          ),
                        ),
                      ),
                    },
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
        if (notes.isNotEmpty)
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
                    semanticsLabel: [
                      if (rooms.isNotEmpty) '${l10n.searchResultCount(rooms.length)}.',
                      ...notes,
                    ].join(' '),
                    style: Theme.of(context).textTheme.bodySmall,
                  ),
                ),
              ),
            ),
          ),
      ],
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

/// The highlighted icon of an ad on its own map, larger than the others.
Size _adIcon(Size icon) => Size(icon.width * 1.3, icon.height * 1.5);

/// How far below the ad the rooms stand that would be hidden by it.
double _belowAd(Size icon) => (_adIcon(icon).height + icon.height) / 2;

/// The rooms whose icons would cover the highlighted ad, or the one icon that stands below it for them.
List<SearchResultItem> besideAd(List<SearchResultItem> items, LatLng ad, double zoom, Size icon) {
  const crs = Epsg3857();
  final centre = crs.latLngToOffset(ad, zoom);
  final wide = (_adIcon(icon).width + icon.width) / 2;
  final below = _belowAd(icon);
  return [
    for (final item in items)
      if (crs.latLngToOffset(item.area!, zoom) - centre case Offset(:final dx, :final dy)
          when dx.abs() < wide && dy > -below && dy < below + icon.height)
        item,
  ];
}

class _Pins extends StatelessWidget {
  const _Pins({required this.items, required this.ad, required this.chosen, required this.onTap});

  final List<SearchResultItem> items;
  final SearchResultItem? ad;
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
    final camera = MapCamera.of(context);
    final zoom = step(camera.zoom);
    final at = ad?.area;
    final near = at == null ? const <SearchResultItem>[] : besideAd(items, at, zoom, size);
    final groups = [
      for (final group in groupForMap([...items.where((item) => !near.contains(item))], zoom, size))
        (group.first.area!, group),
      if (at != null && near.isNotEmpty)
        (camera.screenOffsetToLatLng(camera.latLngToScreenOffset(at) + Offset(0, _belowAd(size))), near),
    ];
    return MarkerLayer(
      markers: [
        for (final (point, group) in groups)
          Marker(
            key: ValueKey(group.first.listingId),
            point: point,
            width: size.width,
            height: size.height,
            child: _Pin(
              chosen: group.length == 1 && group.single.listingId == chosen,
              framed: ad != null && group.length == 1 && group.single.listingId == chosen,
              label: group.length == 1
                  ? l10n.priceSemantics(_price(group.single), group.single.basis.label(l10n))
                  : l10n.searchResultCount(group.length),
              colour: group.length > 1
                  ? colours.secondaryContainer
                  // On the map of an ad that colour is the ad's own.
                  : group.single.listingId == chosen && ad == null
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
        if (ad case final item? when at != null)
          Marker(
            key: const ValueKey('ad'),
            point: at,
            width: _adIcon(size).width,
            height: _adIcon(size).height,
            child: _AdPin(price: _price(item), basis: item.basis.label(l10n)),
          ),
      ],
    );
  }

  static String _price(SearchResultItem item) => Formatters.money(item.price.amount, currency: item.price.currency);
}

/// The ad whose map this is. Not a button: it is already open below this page.
class _AdPin extends StatelessWidget {
  const _AdPin({required this.price, required this.basis});

  final String price;
  final String basis;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    // The same bright colour in both themes: the map is light or dark, the ad stands out on each.
    const colours = darkColorScheme;
    final text = Theme.of(context).textTheme;
    final small = text.labelSmall?.copyWith(color: colours.onTertiary);
    return Semantics(
      container: true,
      label: '${l10n.mapThisRoom}. ${l10n.priceSemantics(price, basis)}',
      excludeSemantics: true,
      child: IgnorePointer(
        child: Material(
          color: colours.tertiary,
          elevation: 6,
          shape: RoundedRectangleBorder(
            borderRadius: BorderRadius.circular(Radii.m),
            side: BorderSide(color: colours.onTertiary, width: 2.5),
          ),
          child: Padding(
            padding: const EdgeInsets.all(Space.xs),
            child: FittedBox(
              fit: BoxFit.scaleDown,
              child: Column(
                mainAxisSize: MainAxisSize.min,
                children: [
                  Row(
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      Icon(Icons.home, size: Sizes.iconS, color: colours.onTertiary),
                      const SizedBox(width: Space.xs),
                      Text(l10n.mapThisRoom, style: small),
                    ],
                  ),
                  Text(
                    price,
                    style: withWeight(text.titleMedium!, FontWeight.w700).copyWith(color: colours.onTertiary),
                  ),
                  Text(basis, style: small),
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }
}

class _Pin extends StatelessWidget {
  const _Pin({
    required this.label,
    required this.chosen,
    required this.framed,
    required this.colour,
    required this.onTap,
    required this.child,
  });

  final bool chosen;

  /// Chosen on the map of an ad, where another colour would look like the ad itself.
  final bool framed;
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
        side: BorderSide(
          color: framed ? Theme.of(context).colorScheme.onSurface : Theme.of(context).colorScheme.surface,
          width: framed ? 2.5 : 1.5,
        ),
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
