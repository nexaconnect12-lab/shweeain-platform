import 'package:flutter_map/flutter_map.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:latlong2/latlong.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shweeain_mobile/core/map/map_config.dart';
import 'package:shweeain_mobile/core/routing/app_routes.dart';
import 'package:shweeain_mobile/features/search/data/search_models.dart';
import 'package:shweeain_mobile/features/search/ui/listing_detail_page.dart';
import 'package:shweeain_mobile/features/search/ui/place_map.dart';
import 'package:shweeain_mobile/features/search/ui/results_map_page.dart';
import 'package:shweeain_mobile/features/search/ui/rooms_map.dart';

import '../../helpers/fake_api.dart';
import '../../helpers/test_app.dart';

Map<String, Object?> _at(int n, double lat, double lng, {Map<String, Object?> changes = const {}}) => syntheticItem(
  n,
  changes: {
    'approximateLocation': {'lat': lat, 'lng': lng},
    ...changes,
  },
);

MapCamera _camera(WidgetTester tester) => MapCamera.of(tester.element(find.byType(TileLayer)));

/// Notes which pictures the map asks for.
class _Asked extends TileProvider {
  _Asked(this.tiles);

  final Set<TileCoordinates> tiles;

  @override
  ImageProvider getImage(TileCoordinates coordinates, TileLayer options) {
    tiles.add(coordinates);
    return MemoryImage(TileProvider.transparentImage);
  }
}

Future<void> _openMap(WidgetTester tester) async {
  await tester.tap(find.widgetWithText(TextButton, 'Map'));
  await tester.pumpAndSettle();
}

void main() {
  test('positions are read only when they are places', () {
    expect(parsePoint({'lat': 1.3, 'lng': 103}), const LatLng(1.3, 103));
    for (final json in <Object?>[
      null,
      <String, Object?>{},
      {'lat': '1.3', 'lng': 103.8},
      {'lat': 91, 'lng': 103.8},
      {'lat': 1.3, 'lng': 200},
    ]) {
      expect(parsePoint(json), isNull, reason: '$json');
    }
  });

  test('the searched part of the map is one the server accepts', () {
    final whole = MapArea.of(LatLngBounds(const LatLng(-10, 90), const LatLng(20, 120)));
    expect((whole.south, whole.west, whole.north, whole.east), (1.16, 103.60, 1.48, 104.09));
    expect(whole.north - whole.south, lessThanOrEqualTo(0.5));
    expect(whole.east - whole.west, lessThanOrEqualTo(0.5));
    for (final (lat, lng) in [(1.3, 103.8), (1.16, 103.6), (1.48, 104.09)]) {
      final tiny = MapArea.of(LatLngBounds(LatLng(lat, lng), LatLng(lat + 0.0001, lng + 0.0001)));
      expect(tiny.north - tiny.south, greaterThanOrEqualTo(0.005));
      expect(tiny.east - tiny.west, greaterThanOrEqualTo(0.005));
      expect(tiny.south, greaterThanOrEqualTo(1.16));
      expect(tiny.north, lessThanOrEqualTo(1.4800001));
    }
  });

  test('icons that would cover each other become one', () {
    final items = [
      for (final json in [_at(1, 1.30, 103.80), _at(2, 1.3001, 103.8001), _at(3, 1.40, 103.90)])
        SearchResultItem.fromJson(json)!,
    ];
    expect([for (final g in groupForMap(items, 12, const Size(88, 48))) g.length], [2, 1]);
    expect([for (final g in groupForMap(items, 3, const Size(88, 48))) g.length], [3]);
  });

  testWidgets('a map fetches only the pictures of the place it shows', (tester) async {
    final tiles = <TileCoordinates>{};
    final api = FakeApi(listings: [_at(1, 1.30, 103.75)]);
    await pumpApp(tester, api: api, mapTiles: () => _Asked(tiles));
    await _openMap(tester);
    expect({for (final t in tiles) t.z}, {16}, reason: 'not the whole country first');
    // 400 x 800 points of pictures with 256 points.
    expect(tiles.length, inInclusiveRange(4, 15));
  });

  testWidgets('a map built before the screen has a size still goes to the rooms', (tester) async {
    final tiles = <TileCoordinates>{};
    // Two: one alone is shown near whatever the size is.
    final api = FakeApi(listings: [_at(1, 1.30, 103.80), _at(2, 1.31, 103.81)]);
    await pumpApp(tester, api: api, size: Size.zero, start: AppRoutes.resultsMap, mapTiles: () => _Asked(tiles));
    tester.view.physicalSize = const Size(400, 800);
    await tester.pumpAndSettle();
    expect(_camera(tester).zoom, greaterThan(13));
    expect({for (final t in tiles) t.z}, hasLength(1));
  });

  testWidgets('the small map of an ad fetches only what it shows', (tester) async {
    final tiles = <TileCoordinates>{};
    final item = syntheticItem(1);
    await pumpApp(
      tester,
      api: FakeApi(listings: [item], details: {'${item['listingId']}': syntheticDetail(1)}),
      size: const Size(400, 1600),
      start: AppRoutes.listing('${item['listingId']}'),
      mapTiles: () => _Asked(tiles),
    );
    expect({for (final t in tiles) t.z}, hasLength(1));
    expect(tiles.length, inInclusiveRange(2, 6));
  });

  testWidgets('the results stand on a map with their price, and a tap shows a card that opens the ad', (tester) async {
    final api = FakeApi(
      listings: [
        _at(1, 1.30, 103.75),
        _at(2, 1.42, 103.90),
        syntheticItem(3, changes: {'approximateLocation': null}),
      ],
    );
    await pumpApp(tester, api: api);
    await _openMap(tester);

    expect(find.text(r'S$801'), findsOneWidget);
    expect(find.text('whole room'), findsNWidgets(2), reason: 'a price never stands without its basis');
    expect(find.textContaining('not at the exact home'), findsOneWidget);
    expect(find.textContaining('1 room is not on the map'), findsOneWidget);
    expect(find.text(MapConfig.attribution), findsOneWidget);
    expect(find.text('Search this area'), findsNothing);
    final request = api.requests.lastWhere((r) => r.url.path == '/search/v1/listings');
    expect(request.url.queryParameters, {'pageSize': '50', 'counted': 'false'});

    // The card changes with the icon, and a tap beside it puts it away.
    await tester.tap(find.text(r'S$801'));
    await tester.pumpAndSettle();
    expect(find.text('Synthetic room 1'), findsOneWidget);
    await tester.tap(find.byTooltip('Close'));
    await tester.pumpAndSettle();
    expect(find.text('Synthetic room 1'), findsNothing);
    await tester.tap(find.text(r'S$802'));
    await tester.pumpAndSettle();
    expect(find.text('Synthetic room 2'), findsOneWidget);
    final camera = _camera(tester);
    await tester.tap(find.text('Synthetic room 2'));
    await tester.pumpAndSettle();
    expect(find.byType(ResultsMapPage), findsNothing);
    expect(tester.widget<ListingDetailPage>(find.byType(ListingDetailPage)).id, listingId(2));
    await tester.pageBack();
    await tester.pumpAndSettle();
    expect((_camera(tester).center, _camera(tester).zoom), (camera.center, camera.zoom), reason: 'as it was left');
    expect(find.text('Synthetic room 2'), findsOneWidget);
  });

  testWidgets('after moving the map that part can be searched', (tester) async {
    final api = FakeApi(listings: [_at(1, 1.35, 103.80)]);
    await pumpApp(tester, api: api);
    await _openMap(tester);

    await tester.drag(find.byType(FlutterMap), const Offset(-120, 90));
    await tester.pumpAndSettle();
    final before = _camera(tester).center;
    await tester.tap(find.text('Search this area'));
    await tester.pumpAndSettle();

    final location = api.searchBodies.last['location']! as Map;
    final viewport = location['viewport'] as Map;
    expect(viewport['south'] as double, lessThan(before.latitude));
    expect(viewport['north'] as double, greaterThan(before.latitude));
    expect(_camera(tester).center, before, reason: 'the map stays where the person put it');
    expect(find.text('Search this area'), findsNothing);
  });

  testWidgets('a group comes closer, and rooms of one square open as a list', (tester) async {
    final api = FakeApi(
      listings: [
        _at(1, 1.3000, 103.8000),
        _at(2, 1.3000, 103.8000),
        _at(3, 1.3020, 103.8020),
        _at(4, 1.4200, 103.9500),
      ],
    );
    await pumpApp(tester, api: api);
    await _openMap(tester);
    final far = _camera(tester).zoom;

    await tester.tap(find.text('3 rooms'));
    await tester.pumpAndSettle();
    expect(_camera(tester).zoom, greaterThan(far));

    await tester.tap(find.text('2 rooms'));
    await tester.pumpAndSettle();
    expect(find.text('Synthetic room 1'), findsOneWidget);
    await tester.tap(find.text('Synthetic room 1'));
    await tester.pumpAndSettle();
    expect(tester.widget<ListingDetailPage>(find.byType(ListingDetailPage)).id, listingId(1));
  });

  testWidgets('no rooms and a failed search are said', (tester) async {
    final api = FakeApi();
    await pumpApp(tester, api: api);
    await _openMap(tester);
    expect(find.textContaining('No rooms match here'), findsOneWidget);

    api.offline = true;
    await tester.drag(find.byType(FlutterMap), const Offset(-120, 90));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Search this area'));
    await tester.pumpAndSettle();
    expect(find.text('Try again'), findsOneWidget);
    api.offline = false;
    await tester.tap(find.text('Try again'));
    await tester.pumpAndSettle();
    expect(find.text('Try again'), findsNothing);
  });

  // The squares are 150 m apart: nearer together than an icon is wide, as near as the map goes by itself.
  const west = (1.35218, 103.87886);
  const east = (1.35218, 103.88021);

  testWidgets('a tap on a group of rooms in neighbouring squares shows them apart', (tester) async {
    await pumpApp(
      tester,
      api: FakeApi(listings: [_at(1, west.$1, west.$2), _at(2, east.$1, east.$2), _at(3, east.$1, east.$2)]),
    );
    await _openMap(tester);
    await tester.tap(find.text('3 rooms'));
    await tester.pumpAndSettle();
    expect(find.text(r'S$801'), findsOneWidget);

    // All in one square: their list.
    await tester.tap(find.text('2 rooms'));
    await tester.pumpAndSettle();
    expect(find.byType(BottomSheet), findsOneWidget);
    expect(find.text('Synthetic room 2'), findsOneWidget);
  });

  testWidgets('a group never stays as it is when tapped, whatever the screen and text size', (tester) async {
    for (final (size, scale) in [
      (const Size(320, 568), 1.0),
      (const Size(320, 568), 2.0),
      (const Size(400, 800), 2.0),
      (const Size(852, 393), 1.0),
    ]) {
      await pumpApp(
        tester,
        api: FakeApi(listings: [_at(1, west.$1, west.$2), _at(2, east.$1, east.$2)]),
        size: size,
        textScale: scale,
        start: AppRoutes.resultsMap,
      );
      await tester.tap(find.text('2 rooms'));
      await tester.pumpAndSettle();
      final apart = find.text('2 rooms').evaluate().isEmpty;
      expect(apart || find.byType(BottomSheet).evaluate().isNotEmpty, isTrue, reason: '$size $scale');
      await tester.pumpWidget(const SizedBox());
    }
  });

  testWidgets('the card of a room goes when a group is tapped', (tester) async {
    final api = FakeApi(listings: [_at(1, 1.30, 103.75), _at(2, west.$1, west.$2), _at(3, east.$1, east.$2)]);
    await pumpApp(tester, api: api);
    await _openMap(tester);
    await tester.tap(find.text(r'S$801'));
    await tester.pumpAndSettle();
    expect(find.text('Synthetic room 1'), findsOneWidget);
    await tester.tap(find.text('2 rooms'));
    await tester.pumpAndSettle();
    expect(find.text('Synthetic room 1'), findsNothing);
  });

  testWidgets('held sideways, the chosen price is whole and not behind its card', (tester) async {
    for (final (price, title) in [(r'S$802', 'Synthetic room 2'), (r'S$801', 'Synthetic room 1')]) {
      await pumpApp(
        tester,
        api: FakeApi(listings: [_at(1, 1.35, 103.80), _at(2, 1.30, 103.85)]),
        size: const Size(852, 393),
        start: AppRoutes.resultsMap,
      );
      await tester.tap(find.text(price).first);
      await tester.pumpAndSettle();
      final icon = tester.getRect(find.ancestor(of: find.text(price).first, matching: find.byType(InkWell)).first);
      final card = tester.getRect(find.ancestor(of: find.text(title), matching: find.byType(Card)).first);
      expect(icon.top, greaterThanOrEqualTo(tester.getRect(find.byType(FlutterMap)).top), reason: price);
      expect(icon.bottom, lessThanOrEqualTo(card.top), reason: price);
      await tester.pumpWidget(const SizedBox());
    }
  });

  testWidgets('a screen reader hears the map, the card of a tapped icon and how many rooms there are', (tester) async {
    final semantics = tester.ensureSemantics();
    await pumpApp(tester, api: FakeApi(listings: [_at(1, 1.30, 103.75), _at(2, 1.42, 103.90)]));
    await _openMap(tester);
    final map = tester.semantics.simulatedAccessibilityTraversal().map((n) => n.label);
    expect(map, containsAll(['Map', startsWith('OneMap'), startsWith('2 rooms. The prices')]));

    await tester.tap(find.text(r'S$801'));
    await tester.pumpAndSettle();
    final card = tester.semantics
        .simulatedAccessibilityTraversal()
        .map((n) => n.getSemanticsData())
        .singleWhere((d) => d.label.contains('Synthetic room 1'));
    expect(card.flagsCollection.isLiveRegion, isTrue);
    expect(card.flagsCollection.isButton, isTrue);
    semantics.dispose();
  });

  testWidgets('an ad shows its area and station on a small map that opens large', (tester) async {
    final semantics = tester.ensureSemantics();
    final item = syntheticItem(1);
    final api = FakeApi(listings: [item], details: {'${item['listingId']}': syntheticDetail(1)});
    await pumpApp(tester, api: api, size: const Size(400, 1600), start: AppRoutes.listing('${item['listingId']}'));

    expect(find.byType(PlaceMap), findsOneWidget);
    expect(find.text('Show on map'), findsNothing);
    final circle = tester.widget<CircleLayer<Object>>(find.byType(CircleLayer<Object>)).circles.single;
    expect((circle.point, circle.radius, circle.useRadiusInMeter), (const LatLng(1.302, 103.802), 110, true));

    expect(find.byIcon(Icons.fullscreen), findsOneWidget);
    await tester.tap(find.bySemanticsLabel('Open the map'));
    await tester.pumpAndSettle();
    expect(find.widgetWithText(AppBar, 'Map'), findsOneWidget);
    await tester.pageBack();
    await tester.pumpAndSettle();
    expect(find.byType(PlaceMap), findsOneWidget);
    semantics.dispose();
  });

  testWidgets('an ad that names only the town shows the station alone', (tester) async {
    final item = syntheticItem(1, changes: {'approximateLocation': null});
    final api = FakeApi(listings: [item], details: {'${item['listingId']}': syntheticDetail(1)});
    await pumpApp(tester, api: api, size: const Size(400, 1600), start: AppRoutes.listing('${item['listingId']}'));
    expect(find.byType(PlaceMap), findsOneWidget);
    expect(find.byType(CircleLayer<Object>), findsNothing);
    expect(find.textContaining('The circle shows'), findsNothing);
  });

  group('the large map of an ad', () {
    const lat = 1.3000, lng = 103.8000;

    FakeApi around(List<Map<String, Object?>> others, {Map<String, Object?> changes = const {}}) {
      final ad = _at(1, lat, lng, changes: changes);
      return FakeApi(
        listings: [ad, ...others],
        details: {for (var n = 1; n <= 3; n++) listingId(n): syntheticDetail(n)},
      );
    }

    List<Map<String, Object?>> asked(FakeApi api) => [
      for (final body in api.searchBodies)
        if ((body['location'] as Map?)?['viewport'] != null) body,
    ];

    Future<void> open(WidgetTester tester, FakeApi api, {Size size = const Size(400, 1600)}) async {
      await pumpApp(tester, api: api, size: size, start: AppRoutes.listing(listingId(1)));
      await tester.ensureVisible(find.byIcon(Icons.fullscreen));
      await tester.pumpAndSettle();
      expect(asked(api), isEmpty, reason: 'rooms nearby only when the large map is opened');
      await tester.tap(find.byIcon(Icons.fullscreen), warnIfMissed: false);
      await tester.pumpAndSettle();
      expect(find.byType(PlaceMapPage), findsOneWidget);
    }

    Finder onMap(Finder what) => find.descendant(of: find.byType(PlaceMapPage), matching: what);

    testWidgets('highlights the ad and shows the others; price, card, ad and back to the same map', (tester) async {
      final semantics = tester.ensureSemantics();
      final api = around([_at(2, lat + 0.0035, lng), _at(3, lat - 0.0035, lng - 0.0005)]);
      await open(tester, api);

      expect(
        asked(api).single.keys,
        unorderedEquals(['filterVersion', 'country', 'sort', 'location']),
        reason: 'without the filters of a search',
      );
      expect(onMap(find.text('This room')), findsOneWidget);
      expect(onMap(find.text(r'S$801')), findsOneWidget, reason: 'the ad only once');
      expect(onMap(find.text(r'S$802')), findsOneWidget);
      expect(onMap(find.text(r'S$803')), findsOneWidget);
      expect(
        find.bySemanticsLabel(RegExp('^2 rooms. The prices stand roughly')),
        findsOneWidget,
        reason: 'a screen reader hears how many',
      );
      expect(find.bySemanticsLabel(RegExp('^This room. ')), findsOneWidget);

      // The ad itself is open already: a tap on it does nothing.
      await tester.tap(onMap(find.text('This room')), warnIfMissed: false);
      // Longer than a double tap, which would bring the map nearer.
      await tester.pump(const Duration(milliseconds: 500));
      await tester.pumpAndSettle();
      expect(find.text('Synthetic room 1'), findsNothing);

      await tester.tap(find.text(r'S$802'));
      await tester.pumpAndSettle();
      final before = _camera(tester).center;
      await tester.tap(find.text('Synthetic room 2'));
      await tester.pumpAndSettle();
      expect(tester.widget<ListingDetailPage>(find.byType(ListingDetailPage)).id, listingId(2));

      await tester.pageBack();
      await tester.pumpAndSettle();
      expect(find.byType(PlaceMapPage), findsOneWidget);
      expect(_camera(tester).center, before);
      expect(find.text('Synthetic room 2'), findsOneWidget, reason: 'its card still stands there');
      semantics.dispose();
    });

    testWidgets('a room in the same square stands beside the ad, several open as a list', (tester) async {
      await open(tester, around([_at(2, lat, lng)]));
      final ad = tester.getRect(find.byKey(const ValueKey('ad')));
      final other = tester.getRect(find.byKey(ValueKey(listingId(2))));
      expect(ad.overlaps(other.deflate(1)), isFalse);
      await tester.tap(find.text(r'S$802'));
      await tester.pumpAndSettle();
      expect(find.text('Synthetic room 2'), findsOneWidget);

      await tester.pumpWidget(const SizedBox());
      await open(tester, around([_at(2, lat, lng), _at(3, lat, lng)]));
      await tester.tap(onMap(find.text('2 rooms')));
      await tester.pumpAndSettle();
      expect(find.byType(BottomSheet), findsOneWidget);
    });

    testWidgets('rooms in the next squares come apart from the ad and each other', (tester) async {
      await open(tester, around([_at(2, lat, lng + 0.00135), _at(3, lat, lng - 0.00135)]));
      for (var taps = 0; taps < 3 && onMap(find.text('2 rooms')).evaluate().isNotEmpty; taps++) {
        await tester.tap(onMap(find.text('2 rooms')));
        await tester.pumpAndSettle();
      }

      expect(onMap(find.text('This room')), findsOneWidget);
      expect(find.byType(BottomSheet), findsNothing);
      final icons = [
        for (final key in ['ad', listingId(2), listingId(3)]) tester.getRect(find.byKey(ValueKey(key))),
      ];
      expect(icons[0].overlaps(icons[1]) || icons[0].overlaps(icons[2]) || icons[1].overlaps(icons[2]), isFalse);
    });

    testWidgets('after moving it the rooms there can be looked for, and the ad stays', (tester) async {
      final api = around([_at(2, lat + 0.0035, lng)]);
      await open(tester, api);
      expect(find.text('Search this area'), findsNothing);
      await tester.drag(find.byType(FlutterMap), const Offset(0, 120));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Search this area'));
      await tester.pumpAndSettle();
      expect(asked(api), hasLength(2));
      expect(asked(api).last, isNot(asked(api).first));
      expect(onMap(find.text('This room')), findsOneWidget);
    });

    testWidgets('looks for other rooms only where the map stands', (tester) async {
      final api = around([]);
      await open(tester, api);
      final viewport = (asked(api).single['location'] as Map)['viewport'] as Map;
      final seen = _camera(tester).visibleBounds;
      // The sentences below the map come later and take a little of its height.
      expect(viewport['south'] as double, closeTo(seen.south, 0.002));
      expect(viewport['north'] as double, closeTo(seen.north, 0.002));
      expect(viewport['west'] as double, closeTo(seen.west, 0.0001));
      expect(viewport['east'] as double, closeTo(seen.east, 0.0001));
    });

    testWidgets('turning the phone looks for the rooms that come into sight, and the ad stays in it', (tester) async {
      // The station far below the ad: on a low map both only fit from further away.
      final api = around(
        [_at(2, lat + 0.002, lng + 0.006)],
        changes: {
          'nearestStation': {
            ...syntheticItem(1)['nearestStation']! as Map<String, Object?>,
            'location': {'lat': lat - 0.006, 'lng': lng},
          },
        },
      );
      await pumpApp(tester, api: api, start: AppRoutes.listingMap(listingId(1)));
      expect(asked(api), hasLength(1));

      void turn(Size size) => tester.view.physicalSize = size * tester.view.devicePixelRatio;
      turn(const Size(800, 400));
      await tester.pumpAndSettle();
      expect(asked(api), hasLength(2), reason: 'once for a turn');
      final viewport = (asked(api).last['location'] as Map)['viewport'] as Map;
      final seen = _camera(tester).visibleBounds;
      expect(viewport['west'] as double, closeTo(seen.west, 0.0005));
      expect(viewport['east'] as double, closeTo(seen.east, 0.0005));
      final map = tester.getRect(find.byType(FlutterMap));
      final ad = tester.getRect(find.byKey(const ValueKey('ad')));
      expect(map.contains(ad.topLeft) && map.contains(ad.bottomRight), isTrue, reason: '$map $ad');

      // Moved by hand first: nothing is asked for by itself, the button is there.
      await tester.drag(find.byType(FlutterMap), const Offset(0, 40));
      await tester.pumpAndSettle();
      turn(const Size(400, 800));
      await tester.pumpAndSettle();
      expect(asked(api), hasLength(2));
      expect(find.text('Search this area'), findsOneWidget);
    });

    testWidgets('turning the phone keeps a chosen price and its card', (tester) async {
      final api = around([_at(2, lat + 0.002, lng)]);
      await pumpApp(tester, api: api, start: AppRoutes.listingMap(listingId(1)));
      await tester.tap(find.text(r'S$802'));
      await tester.pumpAndSettle();
      tester.view.physicalSize = const Size(800, 400) * tester.view.devicePixelRatio;
      await tester.pumpAndSettle();
      expect(find.text('Synthetic room 2'), findsOneWidget);
      expect(asked(api), hasLength(2));
      final map = tester.getRect(find.byType(FlutterMap));
      expect(map.contains(tester.getCenter(find.text(r'S$802').first)), isTrue);
    });

    testWidgets('says when there is no other room', (tester) async {
      // Read out as sentences, without a second full stop between them.
      final semantics = tester.ensureSemantics();
      await open(tester, around([]));
      expect(find.textContaining('No other rooms in this area.'), findsOneWidget);
      expect(find.textContaining('The prices stand roughly'), findsOneWidget);
      expect(onMap(find.text('This room')), findsOneWidget);
      expect(find.bySemanticsLabel(RegExp(r'exact home\. No other rooms')), findsOneWidget);
      semantics.dispose();
    });

    testWidgets('without the other rooms the ad and its station still show', (tester) async {
      final api = around([_at(2, lat + 0.0035, lng)])..offlinePaths.add('/search/v1/listings');
      await open(tester, api);
      expect(find.text('Other rooms could not be loaded.'), findsOneWidget);
      expect(onMap(find.text('This room')), findsOneWidget);
      expect(onMap(find.byType(CircleLayer<Object>)), findsOneWidget);
      expect(find.textContaining('The prices stand roughly'), findsOneWidget);
      expect(find.textContaining('No other rooms'), findsNothing);

      api.offlinePaths.clear();
      await tester.tap(find.text('Try again'));
      await tester.pumpAndSettle();
      expect(find.text('Other rooms could not be loaded.'), findsNothing);
      expect(onMap(find.text(r'S$802')), findsOneWidget);
    });

    testWidgets('an ad that names only the town is not on it, and the page says so', (tester) async {
      // The rooms around the station of the ad.
      await open(tester, around([_at(2, lat, lng), _at(3, lat + 0.003, lng)], changes: {'approximateLocation': null}));
      expect(onMap(find.text('This room')), findsNothing);
      expect(onMap(find.byType(CircleLayer<Object>)), findsNothing);
      expect(onMap(find.text(r'S$801')), findsNothing);
      expect(onMap(find.text(r'S$802')), findsOneWidget);
      expect(find.textContaining('not on the map. The prices are other rooms.'), findsOneWidget);
      expect(find.textContaining('not on the map, because its ad'), findsNothing);
    });

    testWidgets('held sideways and with large text the ad is whole and a price can be tapped', (tester) async {
      for (final (size, scale) in [(const Size(852, 393), 1.0), (const Size(320, 568), 2.0)]) {
        await pumpApp(
          tester,
          api: around([_at(2, lat, lng + 0.005)]),
          size: size,
          textScale: scale,
          start: AppRoutes.listingMap(listingId(1)),
        );
        final map = tester.getRect(find.byType(FlutterMap));
        final ad = tester.getRect(find.byKey(const ValueKey('ad')));
        expect(map.contains(ad.topLeft) && map.contains(ad.bottomRight), isTrue, reason: '$size $map $ad');
        final price = find.text(r'S$802').hitTestable();
        if (size.width > size.height) {
          await tester.tap(price);
          await tester.pumpAndSettle();
          expect(find.text('Synthetic room 2'), findsOneWidget);
        }

        expect(tester.takeException(), isNull);
        await tester.pumpWidget(const SizedBox());
      }
    });
  });
}
