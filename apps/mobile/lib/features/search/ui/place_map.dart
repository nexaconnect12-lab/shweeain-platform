import 'package:flutter_map/flutter_map.dart';
import 'package:latlong2/latlong.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/design/tokens.dart';
import '../../../core/map/base_map.dart';
import '../../../core/map/map_config.dart';
import '../../../core/widgets/page_scaffold.dart';
import '../../../core/widgets/station_code.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../data/search_models.dart';

/// Where a room is, roughly, and its nearest station. Small in the page, where a tap opens it large.
class PlaceMap extends StatelessWidget {
  const PlaceMap({super.key, required this.area, required this.station});

  final LatLng? area;
  final NearestStation? station;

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
                  ExcludeSemantics(child: IgnorePointer(child: _map(context, interactive: false))),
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
                      child: InkWell(
                        onTap: () => Navigator.of(context, rootNavigator: true).push(
                          MaterialPageRoute<void>(
                            builder: (_) => PageScaffold(
                              appBar: AppBar(title: Text(l10n.mapTitle)),
                              body: Column(
                                children: [
                                  Expanded(child: _map(context, interactive: true)),
                                  if (area != null)
                                    Padding(padding: const EdgeInsets.all(Space.m), child: Text(l10n.mapAreaNote)),
                                ],
                              ),
                            ),
                          ),
                        ),
                      ),
                    ),
                  ),
                ],
              ),
            ),
          ),
          if (area != null) ...[
            const SizedBox(height: Space.xs),
            Text(l10n.mapAreaNote, style: Theme.of(context).textTheme.bodySmall),
          ],
        ],
      ),
    );
  }

  String _said(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final name = station?.name.resolve(Localizations.localeOf(context).languageCode);
    return [l10n.mapTitle, if (name != null) l10n.nearestStation(name)].join('. ');
  }

  Widget _map(BuildContext context, {required bool interactive}) => BaseMap(
    label: _said(context),
    interactive: interactive,
    fit: CameraFit.coordinates(
      coordinates: [?area, ?station?.location],
      padding: const EdgeInsets.fromLTRB(Space.xxxl, Space.xxxl, Space.xxxl, Space.xxxl),
      maxZoom: 16,
    ),
    layers: [
      if (area case final point?) _AreaCircle(point),
      if (station case NearestStation(:final location?, :final codes, :final colours))
        MarkerLayer(
          markers: [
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
        ),
    ],
  );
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
