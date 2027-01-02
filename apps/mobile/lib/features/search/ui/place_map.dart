import 'package:flutter_map/flutter_map.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:latlong2/latlong.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api/api_client.dart';
import '../../../core/api/api_error_view.dart';
import '../../../core/design/tokens.dart';
import '../../../core/map/base_map.dart';
import '../../../core/map/map_config.dart';
import '../../../core/routing/app_routes.dart';
import '../../../core/widgets/fit_text.dart';
import '../../../core/widgets/loading.dart';
import '../../../core/widgets/page_scaffold.dart';
import '../../../core/widgets/station_code.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../data/search_filter.dart';
import '../data/search_models.dart';
import '../state/search_state.dart';
import 'rooms_map.dart';

/// Where a room is, roughly, and its nearest station. Small in the page, where a tap opens it large.
class PlaceMap extends StatelessWidget {
  const PlaceMap({super.key, required this.room});

  final SearchResultItem room;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return Padding(
      padding: const EdgeInsets.only(top: Space.m),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          ClipRRect(
            borderRadius: BorderRadius.circular(Radii.m),
            child: SizedBox(
              height: 180,
              child: Stack(
                fit: StackFit.expand,
                children: [
                  ExcludeSemantics(
                    child: IgnorePointer(
                      child: BaseMap(
                        label: l10n.mapTitle,
                        interactive: false,
                        fit: _around(room),
                        layers: [
                          if (room.area case final point?) _AreaCircle(point),
                          if (room.nearestStation case final station?) _StationMark(station),
                        ],
                      ),
                    ),
                  ),
                  Positioned(
                    top: Space.s,
                    right: Space.s,
                    child: DecoratedBox(
                      decoration: BoxDecoration(
                        color: Theme.of(context).colorScheme.surface,
                        borderRadius: BorderRadius.circular(Radii.s),
                      ),
                      child: Padding(
                        padding: const EdgeInsets.all(Space.xs),
                        child: Icon(Icons.fullscreen, color: Theme.of(context).colorScheme.onSurface),
                      ),
                    ),
                  ),
                  Semantics(
                    container: true,
                    button: true,
                    label: l10n.mapOpen,
                    child: Material(
                      type: MaterialType.transparency,
                      child: InkWell(onTap: () => context.push(AppRoutes.listingMap(room.listingId), extra: room)),
                    ),
                  ),
                ],
              ),
            ),
          ),
          if (room.area != null) ...[
            const SizedBox(height: Space.xs),
            Text(l10n.mapAreaNote, style: Theme.of(context).textTheme.bodySmall),
          ],
        ],
      ),
    );
  }
}

CameraFit _around(SearchResultItem room) => CameraFit.coordinates(
  coordinates: [?room.area, ?room.nearestStation?.location],
  padding: const EdgeInsets.all(Space.xxxl),
  maxZoom: 16,
);

/// The map of an ad on the whole page, with the other rooms close by. An ad without a place of its own (it names only
/// the town) shows those around its station, and says that it is not among them.
class PlaceMapPage extends ConsumerWidget {
  const PlaceMapPage({super.key, required this.id, this.room});

  final String id;

  /// What the ad already knows; without it the server is asked.
  final SearchResultItem? room;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final loaded = room == null ? ref.watch(listingCardProvider(id)) : AsyncData(room);
    return PageScaffold(
      appBar: AppBar(title: FitText(l10n.mapTitle)),
      body: switch (loaded) {
        AsyncData(:final value?) when value.area != null || value.nearestStation?.location != null => _map(
          context,
          l10n,
          value,
        ),
        AsyncData() => ApiErrorView(error: const ApiException(ApiFailure.notFound)),
        AsyncError(:final error) => ApiErrorView(error: error, onRetry: () => ref.invalidate(listingCardProvider(id))),
        _ => const Loading(),
      },
    );
  }

  Widget _map(BuildContext context, AppLocalizations l10n, SearchResultItem room) {
    final station = room.nearestStation;
    final name = station?.name.resolve(Localizations.localeOf(context).languageCode);
    return RoomsMap(
      label: [l10n.mapTitle, if (name != null) l10n.nearestStation(name)].join('. '),
      // People compare what is close by, whatever they searched for last.
      filter: const SearchFilter(),
      around: _around(room),
      ad: room,
      errorText: l10n.mapNearbyFailed,
      below: [if (room.area case final point?) _AreaCircle(point), if (station != null) _StationMark(station)],
      notes: (shown, onMap, {required failed}) => [
        if (room.area == null) l10n.mapOnlyTown,
        if (room.area == null && onMap > 0) l10n.mapNearbyNote,
        if (room.area != null || onMap > 0) l10n.mapRoughNote,
        if (onMap == 0 && shown != null && !failed) l10n.mapNearbyEmpty,
        if (shown?.nextCursor != null) l10n.mapNotAll(onMap),
      ],
    );
  }
}

class _StationMark extends StatelessWidget {
  const _StationMark(this.station);

  final NearestStation station;

  @override
  Widget build(BuildContext context) {
    final NearestStation(:location, :codes, :colours) = station;
    return MarkerLayer(
      markers: [
        if (location != null)
          Marker(
            point: location,
            width: 120,
            height: 32,
            child: ExcludeSemantics(
              child: FittedBox(
                fit: BoxFit.scaleDown,
                child: Row(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    if (codes.isEmpty) const Icon(Icons.train),
                    for (var i = 0; i < codes.length; i++)
                      StationCode(code: codes[i], colour: i < colours.length ? colours[i] : null),
                  ],
                ),
              ),
            ),
          ),
      ],
    );
  }
}

class _AreaCircle extends StatelessWidget {
  const _AreaCircle(this.point);

  final LatLng point;

  @override
  Widget build(BuildContext context) {
    final colour = Theme.of(context).colorScheme.primary;
    return CircleLayer<Object>(
      circles: [
        CircleMarker<Object>(
          point: point,
          radius: MapConfig.areaRadiusMeters,
          useRadiusInMeter: true,
          color: colour.withValues(alpha: 0.25),
          borderColor: colour,
          borderStrokeWidth: 2,
        ),
      ],
    );
  }
}
