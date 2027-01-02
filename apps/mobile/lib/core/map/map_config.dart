import 'package:flutter/foundation.dart';
import 'package:flutter_map/flutter_map.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:http/http.dart' as http;
import 'package:latlong2/latlong.dart';

import 'map_picture_client.dart';

/// The map pictures of the market: OneMap (Singapore Land Authority), which needs no key and covers Singapore only.
/// Whoever serves them sees the phone's internet address and the part of the map shown, never who it is or the ad.
abstract final class MapConfig {
  static const tiles = String.fromEnvironment(
    'SHWEEAIN_MAP_TILES',
    defaultValue: 'https://www.onemap.gov.sg/maps/tiles/Default_HD/{z}/{x}/{y}.png',
  );
  static const darkTiles = String.fromEnvironment(
    'SHWEEAIN_MAP_TILES_DARK',
    defaultValue: 'https://www.onemap.gov.sg/maps/tiles/Night_HD/{z}/{x}/{y}.png',
  );

  /// OneMap asks for its logo and these words on every map.
  static const attribution = 'OneMap © contributors | Singapore Land Authority';
  static const logo = 'https://www.onemap.gov.sg/web-assets/images/logo/om_logo.png';
  static final page = Uri.https('www.onemap.gov.sg');

  /// The zoom levels the provider draws, and how near and far a person can go.
  static const minTileZoom = 11;
  static const maxTileZoom = 19;
  static const minZoom = 10.0;
  static const maxZoom = 18.0;

  /// Where there can be rooms. Narrow enough for one search (`Search:Location:MaxViewportSpanDegrees`).
  static final bounds = LatLngBounds(const LatLng(1.16, 103.60), const LatLng(1.48, 104.09));
  static const centre = LatLng(1.3521, 103.8198);

  /// `Search:Location:MinViewportSpanDegrees`, a little more.
  static const minSpan = 0.0051;

  /// The circle around the centre of a 150 m square, which contains the whole square.
  static const areaRadiusMeters = 110.0;
  static const userAgent = 'com.toheain.app';
  static const maxStoredBytes = 50 * 1000 * 1000;

  static const picturesAtOnce = 4;
}

/// The part of the map a search is limited to.
@immutable
class MapArea {
  const MapArea({required this.south, required this.west, required this.north, required this.east});

  /// What [visible] shows of the market, neither smaller nor larger than the server accepts.
  factory MapArea.of(LatLngBounds visible) {
    final market = MapConfig.bounds;
    (double, double) side(double low, double high, double min, double max) {
      final from = low.clamp(min, max);
      final to = high.clamp(min, max);
      final missing = MapConfig.minSpan - (to - from);
      if (missing <= 0) {
        return (from, to);
      }

      final start = (from - missing / 2).clamp(min, max - MapConfig.minSpan);
      return (start, start + MapConfig.minSpan);
    }

    final (south, north) = side(visible.south, visible.north, market.south, market.north);
    final (west, east) = side(visible.west, visible.east, market.west, market.east);
    return MapArea(south: south, west: west, north: north, east: east);
  }

  final double south;
  final double west;
  final double north;
  final double east;

  Map<String, Object?> toJson() => {'south': south, 'west': west, 'north': north, 'east': east};

  @override
  bool operator ==(Object other) =>
      other is MapArea && other.south == south && other.west == west && other.north == north && other.east == east;

  @override
  int get hashCode => Object.hash(south, west, north, east);
}

/// One for all maps, so that the next one uses the open connections.
final _pictureClientProvider = Provider<MapPictureClient>((ref) {
  final client = MapPictureClient(http.Client(), atOnce: MapConfig.picturesAtOnce);
  ref.onDispose(client.close);
  return client;
});

/// Makes the loader of the map pictures; a map closes its own, so each one gets a new one. Replaced in tests.
final mapTilesProvider = Provider<TileProvider Function()>(
  (ref) =>
      () => NetworkTileProvider(
        httpClient: ref.read(_pictureClientProvider),
        // A picture that does not come leaves a grey square; the icons still stand in the right place.
        silenceExceptions: true,
        cachingProvider: BuiltInMapCachingProvider.getOrCreateInstance(maxCacheSize: MapConfig.maxStoredBytes),
      ),
);
