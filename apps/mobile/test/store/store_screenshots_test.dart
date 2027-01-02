@Tags(['golden'])
library;

import 'dart:async';
import 'dart:convert';
import 'dart:io';
import 'dart:ui' as ui;

import 'package:flutter/rendering.dart';
import 'package:flutter_map/flutter_map.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/io_client.dart';
import 'package:http/testing.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shweeain_mobile/core/routing/app_routes.dart';
import 'package:shweeain_mobile/l10n/generated/app_localizations.dart';

import '../helpers/fake_api.dart';
import '../helpers/fake_auth.dart';
import '../helpers/test_app.dart';

/// Takes the store screenshots (`scripts/store/screenshots.sh`): the real screens of the app with invented ads, drawn
/// room pictures and the public MRT names. No server of ours, no real person or home; only the map comes from OneMap, so
/// this needs the internet. Skipped in ordinary test runs.
const _rooms = String.fromEnvironment('STORE_ROOMS');
const _out = String.fromEnvironment('STORE_OUT');

/// 432 x 768 logical pixels, drawn 2.5 times as large: 1080 x 1920, the 9:16 that Google Play asks for.
final _size = _onPhone ? _phone.physicalSize / _phone.devicePixelRatio : const Size(432, 768);
final _ratio = _onPhone ? _phone.devicePixelRatio : 2.5;

/// On the iPhone simulator (`scripts/ios/store-screenshots.sh`) the script takes the pictures of the whole screen.
const _onPhone = bool.fromEnvironment('STORE_ON_PHONE');
const _root = String.fromEnvironment('STORE_ROOT', defaultValue: '../..');
final _phone = ui.PlatformDispatcher.instance.views.first;

String _photo(int n) => '00000000-0000-4000-9000-${n.toString().padLeft(12, '0')}';

List<int> _picture(String id) => File('$_rooms/room-${int.parse(id.split('-').last)}.jpg').readAsBytesSync();

class _Response extends Stream<List<int>> implements HttpClientResponse {
  _Response(this._bytes);

  final List<int> _bytes;

  @override
  int get statusCode => 200;

  @override
  int get contentLength => _bytes.length;

  @override
  HttpClientResponseCompressionState get compressionState => HttpClientResponseCompressionState.notCompressed;

  @override
  StreamSubscription<List<int>> listen(
    void Function(List<int>)? onData, {
    Function? onError,
    void Function()? onDone,
    bool? cancelOnError,
  }) => Stream.value(_bytes).listen(onData, onError: onError, onDone: onDone, cancelOnError: cancelOnError);

  @override
  dynamic noSuchMethod(Invocation invocation) => null;
}

class _Request implements HttpClientRequest {
  _Request(this._url);

  final Uri _url;

  @override
  Future<HttpClientResponse> close() async => _Response(_picture(_url.pathSegments[3]));

  @override
  dynamic noSuchMethod(Invocation invocation) => null;
}

class _RealHttp extends HttpOverrides {}

/// The internet, which tests otherwise do not reach: for the map and its logo only.
final HttpClient _internet = HttpOverrides.runWithHttpOverrides(HttpClient.new, _RealHttp());

/// Serves the drawn rooms to [Image.network].
class _PhotoClient implements HttpClient {
  @override
  Future<HttpClientRequest> getUrl(Uri url) async =>
      url.host.endsWith('onemap.gov.sg') ? _internet.getUrl(url) : _Request(url);

  @override
  dynamic noSuchMethod(Invocation invocation) => null;
}

final _location = jsonDecode(File('$_root/data/seed/location/singapore-v1.json').readAsStringSync()) as Map;
final _reference = jsonDecode(File('$_root/data/seed/reference/reference-v3.json').readAsStringSync()) as Map;
final _colours = {for (final l in _location['transitLines'] as List) (l as Map)['code']: l['colour']};

List<Map<String, Object?>> get _stations => [
  for (final (i, s) in (_location['transitStations'] as List).cast<Map>().indexed)
    {
      'stationId': i + 1,
      'name': s['name'],
      'lines': [
        for (final l in (s['lines'] as List).cast<Map>())
          {'lineCode': l['lineCode'], 'stationCode': l['stationCode'], 'colour': _colours[l['lineCode']]},
      ],
      'interchange': (s['lines'] as List).length > 1,
      'location': {'lat': s['latitude'], 'lng': s['longitude']},
    },
];

Map<String, Object?> _near(String name, int meters) {
  final s = _stations.firstWhere((s) => (s['name']! as Map)['en'] == name);
  final lines = (s['lines']! as List).cast<Map>();
  return {
    'stationId': s['stationId'],
    'name': s['name'],
    'codes': [for (final l in lines) l['stationCode']],
    'lineColours': [for (final l in lines) l['colour']],
    'distanceM': meters,
    'straightLine': true,
    'location': s['location'],
  };
}

/// A square about as far from the station as the ad says.
Map<String, Object?> _area(String name, int meters) {
  final at = _stations.firstWhere((s) => (s['name']! as Map)['en'] == name)['location']! as Map;
  return {'lat': (at['lat'] as num) + meters * 0.0000064, 'lng': (at['lng'] as num) - meters * 0.0000064};
}

int _amenity(String key) => (_reference['amenities'] as List).indexWhere((a) => (a as Map)['key'] == key) + 1;

/// The ordinary stand-in server, with the public stations, lines and amenities instead of the synthetic ones.
class _StoreApi extends FakeApi {
  _StoreApi({super.listings, super.details, super.count});

  static http.Response _json(Object body) =>
      http.Response.bytes(utf8.encode(jsonEncode(body)), 200, headers: {'content-type': 'application/json'});

  @override
  // ignore: overridden_fields
  late final http.Client client = MockClient((request) async {
    switch (request.url.path) {
      case '/search/v1/transit/stations':
        final q = (request.url.queryParameters['q'] ?? '').toLowerCase();
        return _json({
          'items': [
            for (final s in _stations)
              if ('${(s['name']! as Map)['en']}'.toLowerCase().contains(q)) s,
          ],
        });
      case '/search/v1/transit/directory':
        return _json({'items': _stations});
      case '/search/v1/transit/lines':
        return _json({'items': _location['transitLines'] as List});
      case '/listings/v1/amenities':
        final all = (_reference['amenities'] as List).cast<Map>();
        return _json({
          'groups': [
            for (final c in (_reference['amenityCategories'] as List).cast<Map>())
              {
                'key': c['key'],
                'name': c['name'],
                'amenities': [
                  for (final (i, a) in all.indexed)
                    if (a['categoryKey'] == c['key']) {'id': i + 1, 'name': a['name'], 'active': true},
                ],
              },
          ],
        });
    }
    final copy = http.Request(request.method, request.url)
      ..headers.addAll(request.headers)
      ..bodyBytes = request.bodyBytes;
    return http.Response.fromStream(await super.client.send(copy));
  });
}

// Without the mark for a confirmed contact number: no ad can have it as long as numbers cannot be confirmed (K-79).
final _ads = [
  syntheticItem(
    1,
    changes: {
      'contactVerified': false,
      'title': {'en': 'Bright common room near Bishan MRT', 'my': 'Bishan MRT အနီး အလင်းရောင်ကောင်းသော အခန်း'},
      'price': {'amount': '850.00', 'currency': 'SGD', 'basis': 'per_room', 'period': 'monthly'},
      'coverPhotoId': _photo(1),
      'photoIds': [_photo(1), _photo(2), _photo(3)],
      'photoCount': 3,
      'nearestStation': _near('Bishan', 450),
      'approximateLocation': _area('Bishan', 450),
    },
  ),
  syntheticItem(
    2,
    changes: {
      'contactVerified': false,
      'title': {'en': 'Bed in a shared room, Wi-Fi included', 'my': 'အခန်းဖော်နှင့် နေရန် ကုတင်တစ်လုံး၊ Wi-Fi ပါ'},
      'arrangement': 'shared_room',
      'price': {'amount': '420.00', 'currency': 'SGD', 'basis': 'per_person', 'period': 'monthly'},
      'coverPhotoId': _photo(4),
      'photoIds': [_photo(4), _photo(2)],
      'photoCount': 2,
      'nearestStation': _near('Paya Lebar', 600),
      'approximateLocation': _area('Paya Lebar', 600),
      'lease': {'availableFrom': '2027-02-01', 'minMonths': 3, 'maxMonths': null, 'termsStated': true},
    },
  ),
  syntheticItem(
    3,
    changes: {
      'contactVerified': false,
      'title': {'en': 'Master room with own bathroom', 'my': 'ကိုယ်ပိုင်ရေချိုးခန်းပါ မာစတာအခန်း'},
      'roomTypes': ['master'],
      'price': {'amount': '1200.00', 'currency': 'SGD', 'basis': 'per_room', 'period': 'monthly'},
      'coverPhotoId': _photo(2),
      'photoIds': [_photo(2), _photo(3), _photo(1), _photo(4)],
      'photoCount': 4,
      'nearestStation': _near('Clementi', 350),
      'approximateLocation': _area('Clementi', 350),
    },
  ),
  syntheticItem(
    4,
    changes: {
      'contactVerified': false,
      'title': {'en': 'Quiet room with study desk', 'my': 'စာကြည့်စားပွဲပါ တိတ်ဆိတ်သော အခန်း'},
      'price': {'amount': '780.00', 'currency': 'SGD', 'basis': 'per_room', 'period': 'monthly'},
      'coverPhotoId': _photo(3),
      'photoIds': [_photo(3), _photo(1)],
      'photoCount': 2,
      'nearestStation': _near('Bedok', 700),
      'approximateLocation': _area('Bedok', 700),
    },
  ),
];

/// More rooms, for the map only.
final _mapAds = [
  ..._ads.take(2),
  for (final (i, (station, meters, price)) in const [
    ('Toa Payoh', 300, '900.00'),
    ('Hougang', 500, '720.00'),
    ('Ang Mo Kio', 400, '680.00'),
    ('MacPherson', 250, '650.00'),
    ('Botanic Gardens', 400, '1100.00'),
  ].indexed)
    syntheticItem(
      5 + i,
      changes: {
        'contactVerified': false,
        'price': {'amount': price, 'currency': 'SGD', 'basis': 'per_room', 'period': 'monthly'},
        'nearestStation': _near(station, meters),
        'approximateLocation': _area(station, meters),
      },
    ),
];

final _detail = syntheticDetail(
  1,
  changes: {
    'title': (_ads.first['title']),
    'description': {
      'en': 'Quiet home with a friendly family. The room has a big window and a wardrobe. Markets and buses are close.',
      'my': 'ဖော်ရွေသော မိသားစုနှင့် အေးချမ်းသော အိမ်။ ပြတင်းပေါက်ကြီးနှင့် အဝတ်ဗီရို ပါသည်။ ဈေးနှင့် ဘတ်စ်ကား နီးသည်။',
    },
    'price': {'amount': 850, 'currency': 'SGD', 'basis': 'per_room', 'period': 'monthly'},
    'deposit': {'status': 'required', 'amount': 850, 'months': 1},
    'utilities': {'status': 'included', 'amount': null},
    'occupancy': {'max': 2, 'current': 0, 'available': 2},
    'amenityIds': [
      for (final k in ['aircon', 'wardrobe', 'wifi', 'washing_machine', 'fridge', 'lift']) _amenity(k),
    ],
    'address': {'street': 'Example Street 12', 'building': null},
    'photos': [
      for (final n in [1, 5, 2]) {'id': _photo(n)},
    ],
  },
);

Map<String, Object?> _draft(int step) => {
  'step': step,
  'countryCode': 'SG',
  'postalCode': '990002',
  'property': {'propertyType': 'hdb', 'flatType': 'four_room', 'ownerStaying': 'yes'},
  'rooms': [
    {'roomType': 'common', 'bathroomType': 'shared', 'furnishing': 'full', 'maxOccupancy': 2},
  ],
  'offer': {
    'arrangement': 'whole_room',
    'roomIndexes': [0],
    'priceAmount': 850,
    'priceBasis': 'per_room',
    'deposit': {'status': 'required', 'months': 1},
    'utilities': {'status': 'included'},
    'availableFrom': '2027-01-15',
    'minLeaseMonths': 6,
  },
  'text': {'titleEn': (_ads.first['title']! as Map)['en'], 'titleMy': (_ads.first['title']! as Map)['my']},
  'photoIds': [
    for (final n in [1, 2, 5]) _photo(n),
  ],
  'contactChannels': ['in_app_chat'],
};

void main() {
  setUpAll(() async {
    // An iPhone shows its own font.
    if (_out.isEmpty || _onPhone) return;
    await loadAppFonts();
  });

  for (final locale in const [Locale('en'), Locale('my')]) {
    final language = locale.languageCode;

    Future<void> settle(WidgetTester tester, {int milliseconds = 60}) async {
      // Pictures are decoded outside the test's own clock.
      for (var i = 0; i < 6; i++) {
        await tester.runAsync(() => Future<void>.delayed(Duration(milliseconds: milliseconds)));
        await tester.pump(const Duration(milliseconds: 100));
      }
      await tester.pumpAndSettle();
    }

    Future<void> shoot(WidgetTester tester, String name) async {
      await settle(tester);
      // The pictures of a map come from the internet.
      bool missing() => tester.widgetList<RawImage>(find.byType(RawImage)).any((image) => image.image == null);
      for (var i = 0; find.byType(FlutterMap).evaluate().isNotEmpty && missing(); i++) {
        if (i == 30) fail('The map did not come.');
        await settle(tester, milliseconds: 150);
      }
      if (_onPhone) {
        final ready = File('$_out/$name-$language.ready')..createSync();
        while (ready.existsSync()) {
          await tester.pump(const Duration(milliseconds: 100));
        }
        return;
      }
      // The layer of the whole view already holds the 2.5 times larger picture.
      final layer = tester.binding.renderViews.first.debugLayer! as OffsetLayer;
      await tester.runAsync(() async {
        final image = await layer.toImage(Offset.zero & (_size * _ratio));
        final data = await image.toByteData(format: ui.ImageByteFormat.png);
        File('$_out/$name-$language.png').writeAsBytesSync(data!.buffer.asUint8List());
        image.dispose();
      });
    }

    void screen(String name, Future<void> Function(WidgetTester, _StoreApi, AppLocalizations) go) {
      testWidgets('$name $language', skip: _out.isEmpty, (tester) async {
        final noShadows = debugDisableShadows;
        debugDisableShadows = false;
        debugNetworkImageHttpClientProvider = _PhotoClient.new;
        try {
          // The home page starts with another room than the results, so the first two pictures differ.
          final ads = switch (name) {
            '1-home' => [_ads[2], _ads[0], _ads[3], _ads[1]],
            '3-map' => _mapAds,
            _ => _ads,
          };
          final api = _StoreApi(listings: ads, details: {listingId(1): _detail}, count: ads.length);
          api.profile
            ..advertiserType = 'owner'
            ..acceptedVersion = 1;
          for (var n = 1; n <= 5; n++) {
            api.post.photos[_photo(n)] = _picture(_photo(n));
          }
          Future<void> start([String? at]) async {
            await pumpApp(
              tester,
              api: api,
              locale: locale,
              size: _size,
              start: at ?? AppRoutes.results,
              tokenStore: MemoryTokenStore(refreshToken: 'stored'),
              mapTiles: () => NetworkTileProvider(
                httpClient: IOClient(_internet),
                cachingProvider: const DisabledMapCachingProvider(),
              ),
            );
            tester.view
              ..devicePixelRatio = _ratio
              ..physicalSize = _size * _ratio;
            await settle(tester);
          }

          _start = start;
          await go(tester, api, await stringsFor(locale));
          await shoot(tester, name);
          final map = find.byType(FlutterMap, skipOffstage: false).evaluate().isNotEmpty;
          await tester.pumpWidget(const SizedBox());
          // Ends the map's own timers; on a simulator this is real waiting.
          if (map) {
            await tester.pump(const Duration(seconds: 30));
          }
        } finally {
          debugDisableShadows = noShadows;
          debugNetworkImageHttpClientProvider = null;
          PaintingBinding.instance.imageCache
            ..clear()
            ..clearLiveImages();
        }
      });
    }

    Future<void> tap(WidgetTester tester, Finder finder) async {
      await tester.ensureVisible(finder);
      await tester.tap(finder);
      await settle(tester);
    }

    Finder tab(String label) => find.descendant(of: find.byType(NavigationBar), matching: find.text(label));

    screen('1-home', (tester, api, l10n) => _start(AppRoutes.search));

    screen('2-search', (tester, api, l10n) => _start());

    screen('3-map', (tester, api, l10n) async {
      await _start();
      await tap(tester, find.text(l10n.mapTitle));
      await tester.tap(find.text(r'S$850'));
    });

    screen('4-room', (tester, api, l10n) async {
      await _start();
      await tap(tester, find.byType(Card).first);
    });

    screen('5-stations', (tester, api, l10n) async {
      await _start();
      await tap(tester, find.text(l10n.placeSearchLabel));
      await tester.enterText(find.byType(TextField).first, 'pa');
      await tester.pump(const Duration(seconds: 1));
      await settle(tester);
      for (final name in ['Toa Payoh', 'Paya Lebar']) {
        await tap(tester, find.text(name).last);
      }
      FocusManager.instance.primaryFocus?.unfocus();
      // Back to the top, where the chosen stations are.
      await tester.drag(find.byType(ListView).last, const Offset(0, 2000));
      await settle(tester);
      expect(find.byType(InputChip), findsNWidgets(2));
    });

    screen('6-filters', (tester, api, l10n) async {
      await _start();
      await tap(tester, find.text(l10n.searchFilters));
    });

    screen('7-photos', (tester, api, l10n) async {
      const id = '00000000-0000-7000-8000-0000000000e1';
      api.post.drafts[id] = {'id': id, 'version': 1, 'data': _draft(6), 'unit': '05-123'};
      await _start();
      await tap(tester, tab(l10n.tabPost));
      // The tiles above the drafts lead to the person's own ads and requests.
      final draft = find.ancestor(of: find.byTooltip(l10n.draftDeleteButton), matching: find.byType(ListTile));
      await tap(tester, draft);
    });

    screen('8-chat', (tester, api, l10n) async {
      final my = language == 'my';
      final title = _ads.first['title']! as Map;
      final talk = api.messaging.addConversation(
        subjectId: listingId(1),
        titleEn: title['en'] as String,
        titleMy: title['my'] as String,
        texts: my
            ? [
                'မင်္ဂလာပါ။ အခန်း ရှိပါသေးသလား။',
                'မင်္ဂလာပါ။ ရှိပါသေးသည်။ ဇန်နဝါရီ 15 ရက်မှ ဝင်နေနိုင်ပါသည်။',
                'စနေနေ့ လာကြည့်လို့ ရမလား။',
                'ရပါသည်။ နေ့လယ် 2 နာရီ အဆင်ပြေပါသလား။',
              ]
            : [
                'Hello! Is the room still available?',
                'Hello, yes. You can move in from 15 January.',
                'May I cook at home?',
                'Yes, light cooking is fine.',
                'Can I come and see it on Saturday?',
                'Sure. Is 2 pm good for you?',
              ],
        mine: [for (var i = 0; i < 6; i++) i.isEven],
        otherReadSeq: my ? 3 : 5,
        at: '2026-12-26T02:00:00Z',
      );
      for (final (i, message) in api.messaging.messages[talk['id']]!.indexed) {
        message['sentAt'] = '2026-12-26T02:${[4, 9, 11, 16, 18, 25][i].toString().padLeft(2, '0')}:00Z';
      }
      await _start();
      await tap(tester, tab(l10n.tabMessages));
      await tap(tester, find.byType(ListTile).first);
    });
  }
}

late Future<void> Function([String? at]) _start;
