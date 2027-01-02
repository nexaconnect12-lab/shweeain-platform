import 'package:flutter_map/flutter_map.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../design/tokens.dart';
import '../share/web_page.dart';
import 'map_config.dart';

/// The map itself with the notice its maker asks for. [layers] stand on top of it.
class BaseMap extends ConsumerStatefulWidget {
  const BaseMap({
    super.key,
    required this.label,
    required this.layers,
    this.controller,
    this.fit,
    this.interactive = true,
    this.pictures = true,
    this.onMoved,
    this.onTap,
    this.onReady,
  });

  /// What a screen reader says of the map itself.
  final String label;
  final List<Widget> layers;
  final MapController? controller;
  final CameraFit? fit;
  final bool interactive;

  /// False until it is known where the map will stand, so that no pictures are fetched for nothing.
  final bool pictures;

  /// Only when a person moved it.
  final VoidCallback? onMoved;

  /// A tap beside everything in [layers].
  final VoidCallback? onTap;
  final VoidCallback? onReady;

  @override
  ConsumerState<BaseMap> createState() => _BaseMapState();
}

class _BaseMapState extends ConsumerState<BaseMap> {
  late final TileProvider _tiles = ref.read(mapTilesProvider)();

  /// The map stands at its place only then; before, it would fetch pictures of the whole country.
  bool _ready = false;

  @override
  Widget build(BuildContext context) {
    // Without a size (the first moment of the app) a map cannot be moved to its place.
    return LayoutBuilder(builder: (context, size) => size.biggest.isEmpty ? const SizedBox.shrink() : _map(context));
  }

  Widget _map(BuildContext context) {
    final dark = Theme.of(context).brightness == Brightness.dark;
    return FlutterMap(
      mapController: widget.controller,
      options: MapOptions(
        initialCenter: MapConfig.centre,
        initialZoom: MapConfig.minTileZoom.toDouble(),
        initialCameraFit: widget.fit,
        minZoom: MapConfig.minZoom,
        maxZoom: MapConfig.maxZoom,
        cameraConstraint: CameraConstraint.containCenter(bounds: MapConfig.bounds),
        backgroundColor: Theme.of(context).colorScheme.surfaceContainerHighest,
        interactionOptions: InteractionOptions(
          // North stays up: a turned map only confuses.
          flags: widget.interactive ? InteractiveFlag.all & ~InteractiveFlag.rotate : InteractiveFlag.none,
        ),
        onPositionChanged: (_, byPerson) {
          if (byPerson) {
            widget.onMoved?.call();
          }
        },
        onTap: (_, _) => widget.onTap?.call(),
        onMapReady: () {
          setState(() => _ready = true);
          widget.onReady?.call();
        },
      ),
      children: [
        if (_ready && widget.pictures)
          TileLayer(
            key: ValueKey(dark),
            urlTemplate: dark ? MapConfig.darkTiles : MapConfig.tiles,
            minNativeZoom: MapConfig.minTileZoom,
            maxNativeZoom: MapConfig.maxTileZoom,
            // Only what is on the screen; the next pictures come when somebody moves the map.
            panBuffer: 0,
            userAgentPackageName: MapConfig.userAgent,
            tileProvider: _tiles,
          ),
        Semantics(label: widget.label, child: const SizedBox.expand()),
        ...widget.layers,
        Semantics(container: true, child: const _Attribution()),
      ],
    );
  }
}

class _Attribution extends ConsumerWidget {
  const _Attribution();

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final colours = Theme.of(context).colorScheme;
    return Align(
      alignment: Alignment.bottomRight,
      child: GestureDetector(
        // Read out, but not as a button: too small for one, and nobody needs it.
        excludeFromSemantics: true,
        onTap: () => openPageOrShowAddress(context, ref, MapConfig.page),
        child: ColoredBox(
          color: colours.surface.withValues(alpha: 0.85),
          child: Padding(
            padding: const EdgeInsets.symmetric(horizontal: Space.xs, vertical: 2),
            child: Row(
              mainAxisSize: MainAxisSize.min,
              children: [
                Image.network(
                  MapConfig.logo,
                  height: 14,
                  width: 14,
                  excludeFromSemantics: true,
                  errorBuilder: (_, _, _) => const SizedBox.shrink(),
                ),
                const SizedBox(width: Space.xs),
                Flexible(
                  child: Text(
                    MapConfig.attribution,
                    maxLines: 2,
                    textScaler: MediaQuery.textScalerOf(context).clamp(maxScaleFactor: 1.3),
                    style: Theme.of(context).textTheme.labelSmall?.copyWith(color: colours.onSurface),
                  ),
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}
