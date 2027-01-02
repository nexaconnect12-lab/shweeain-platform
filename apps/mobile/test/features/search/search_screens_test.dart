import 'dart:async';

import 'package:flutter/rendering.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shweeain_mobile/core/routing/app_routes.dart';
import 'package:shweeain_mobile/core/share/sharer.dart';
import 'package:shweeain_mobile/core/share/web_page.dart';
import 'package:shweeain_mobile/core/widgets/choice_dropdown.dart';
import 'package:shweeain_mobile/core/widgets/distance_label.dart';
import 'package:shweeain_mobile/core/widgets/listing_card.dart';
import 'package:shweeain_mobile/core/widgets/listing_photo.dart';
import 'package:shweeain_mobile/core/widgets/photo_viewer.dart';
import 'package:shweeain_mobile/features/search/data/search_filter.dart';
import 'package:shweeain_mobile/features/search/data/search_models.dart';
import 'package:shweeain_mobile/features/search/state/search_state.dart';
import 'package:shweeain_mobile/features/search/ui/filters_page.dart';
import 'package:shweeain_mobile/features/search/ui/listing_detail_page.dart';
import 'package:shweeain_mobile/features/search/ui/search_page.dart';
import 'package:shweeain_mobile/features/search/ui/place_map.dart';
import 'package:shweeain_mobile/features/search/ui/place_page.dart';
import 'package:shweeain_mobile/features/search/ui/search_widgets.dart';
import 'package:shweeain_mobile/l10n/generated/app_localizations.dart';

import '../../helpers/fake_api.dart';
import '../../helpers/test_app.dart';

class _FakeSharer implements Sharer {
  final shared = <String>[];

  @override
  Future<void> shareText(String text, {String? subject, Rect? origin}) async => shared.add(text);
}

const _my = Locale('my');

Finder _inSearch(Finder finder) => find.descendant(of: find.byType(ListView).first, matching: finder);

Future<void> _scrollTo(WidgetTester tester, Finder finder) => tester.scrollUntilVisible(
  finder,
  300,
  scrollable: find.descendant(of: find.byType(ListView).first, matching: find.byType(Scrollable)).first,
  maxScrolls: 100,
);

Future<void> _openPicker(WidgetTester tester) async {
  await tester.tap(find.text('MRT station, area or postal code'));
  await tester.pumpAndSettle();
}

Future<void> _type(WidgetTester tester, Finder field, String text) async {
  await tester.enterText(field, text);
  // Past the suggestion and count delays.
  await tester.pump(const Duration(milliseconds: 500));
  await tester.pumpAndSettle();
}

void main() {
  group('results', () {
    testWidgets('results come from the search API with price basis, station and badge', (tester) async {
      final api = FakeApi(listings: [syntheticItem(1), syntheticItem(2)]);
      await pumpApp(tester, api: api, size: const Size(400, 1600));

      expect(find.text('Synthetic room 1'), findsOneWidget);
      expect(find.text(r'S$801 / month'), findsOneWidget);
      expect(find.text('whole room'), findsWidgets);
      expect(find.text('Nearest MRT: Synthetic Harbourside'), findsWidgets);
      expect(find.text('About 450 m (straight line)'), findsWidgets);
      expect(find.text('SH1'), findsWidgets);
      expect(find.text('Contact number confirmed'), findsWidgets);
      expect(api.searchBodies.single, {'filterVersion': 1, 'country': 'SG', 'sort': 'best_match'});
    });

    testWidgets('a card shows its cover across the top with the photo count, and one without says so', (tester) async {
      const cover = '00000000-0000-7000-8000-0000000000c1';
      final api = FakeApi(
        listings: [
          syntheticItem(1, changes: {'photoCount': 2, 'coverPhotoId': cover}),
          syntheticItem(2),
        ],
      );
      await pumpApp(tester, api: api, size: const Size(400, 1600));

      final photo = tester.widget<Image>(find.byType(Image));
      expect((photo.image as NetworkImage).url, 'https://api.test/media/v1/photos/$cover/medium');
      expect(find.bySemanticsLabel(RegExp('2 photos')), findsOneWidget);
      expect(find.text('No photo available'), findsOneWidget);
      expect(find.text('2 rooms'), findsOneWidget);
    });

    testWidgets('photos are swiped on the card, loaded one by one, and a tap opens the ad', (tester) async {
      String photo(int n) => '00000000-0000-7000-8000-0000000000c$n';
      Iterable<String> shown() => tester
          .widgetList<Image>(find.byType(Image))
          .map((image) => (image.image as NetworkImage).url.split('/').reversed.elementAt(1));
      final api = FakeApi(
        listings: [
          syntheticItem(
            1,
            changes: {
              'photoCount': 3,
              'coverPhotoId': photo(1),
              'photoIds': [photo(1), photo(2), photo(3)],
            },
          ),
        ],
      );
      await pumpApp(tester, api: api, size: const Size(400, 1600));
      expect(shown(), [photo(1)]);
      expect(find.text('1 / 3'), findsOneWidget);
      expect(find.bySemanticsLabel(RegExp('3 photos')), findsOneWidget);

      await tester.fling(find.byType(PageView), const Offset(-300, 0), 1000);
      await tester.pumpAndSettle();
      expect(shown(), [photo(2)]);
      expect(find.text('2 / 3'), findsOneWidget);
      expect(find.byType(ListingDetailPage), findsNothing);

      await tester.fling(find.byType(PageView), const Offset(300, 0), 1000);
      await tester.pumpAndSettle();
      expect(find.text('1 / 3'), findsOneWidget);

      await tester.tap(find.byType(PageView));
      await tester.pumpAndSettle();
      expect(find.byType(ListingDetailPage), findsOneWidget);
    });

    testWidgets('a card with a photo fits a small phone with double text size in Myanmar', (tester) async {
      final api = FakeApi(
        listings: [
          syntheticItem(1, changes: {'photoCount': 1, 'coverPhotoId': '00000000-0000-7000-8000-0000000000c1'}),
        ],
      );
      await pumpApp(tester, api: api, locale: _my, size: const Size(320, 640), textScale: 2);
      await _scrollTo(tester, find.byType(ListingPhoto));
      expect(tester.takeException(), isNull);
    });

    testWidgets('more results load at the end of the list, each listing once', (tester) async {
      final api = FakeApi(listings: [for (var i = 0; i < 25; i++) syntheticItem(i)]);
      await pumpApp(tester, api: api);

      await _scrollTo(tester, find.text('That is all the rooms for this search.'));
      expect(api.requests.where((r) => r.url.path == '/search/v1/listings'), hasLength(2));
      expect(api.requests.last.url.queryParameters['cursor'], '20');
      await _scrollTo(tester, find.text('Synthetic room 24'));
      expect(find.text('Synthetic room 24'), findsOneWidget);
    });

    testWidgets('a result the app cannot read honestly is left out', (tester) async {
      final api = FakeApi(
        listings: [
          syntheticItem(
            1,
            changes: {
              'price': {'amount': '700.00', 'currency': 'SGD', 'basis': 'per_week', 'period': 'monthly'},
            },
          ),
          syntheticItem(2),
        ],
      );
      await pumpApp(tester, api: api);
      expect(find.text('Synthetic room 1'), findsNothing);
      expect(find.text('Synthetic room 2'), findsOneWidget);
    });

    testWidgets('a move-in date that has come is "Available now" on the card and in the ad', (tester) async {
      // Every test's today is 20 December 2026 (flutter_test_config.dart).
      Map<String, Object?> from(String date) => {
        'lease': {'availableFrom': date, 'minMonths': 6, 'maxMonths': null, 'termsStated': true},
      };
      final api = FakeApi(
        listings: [
          syntheticItem(1, changes: from('2026-12-20')),
          syntheticItem(2, changes: from('2026-12-21')),
        ],
        details: {listingId(1): syntheticDetail(1, changes: from('2026-12-20'))},
      );
      await pumpApp(tester, api: api, size: const Size(400, 2400));
      expect(find.text('Available now'), findsOneWidget);
      expect(find.text('Available from: Dec 21, 2026'), findsOneWidget);
      await tester.tap(find.text('Synthetic room 1'));
      await tester.pumpAndSettle();
      expect(find.text('Available now'), findsOneWidget);
    });

    testWidgets('an unstated lease is said on the card', (tester) async {
      final api = FakeApi(
        listings: [
          syntheticItem(
            1,
            changes: {
              'lease': {'availableFrom': '2027-01-15', 'minMonths': null, 'maxMonths': null, 'termsStated': false},
            },
          ),
        ],
      );
      await pumpApp(tester, api: api, size: const Size(400, 1200));
      expect(find.text('Lease terms not stated'), findsOneWidget);
    });

    testWidgets('a failed search says why and can be tried again', (tester) async {
      final api = FakeApi(listings: [syntheticItem(1)])
        ..failStatus = 500
        ..failTimes = 1;
      await pumpApp(tester, api: api);
      expect(find.text('Something went wrong'), findsOneWidget);

      await tester.tap(find.text('Try again'));
      await tester.pumpAndSettle();
      expect(find.text('Synthetic room 1'), findsOneWidget);
    });

    testWidgets('no connection and too many requests have their own messages', (tester) async {
      final offline = FakeApi()..offline = true;
      await pumpApp(tester, api: offline);
      expect(find.text('No connection'), findsOneWidget);

      final limited = FakeApi()
        ..failStatus = 429
        ..failTimes = 1;
      await pumpApp(tester, api: limited);
      expect(find.text('Too many searches in a short time. Wait a minute, then try again.'), findsOneWidget);
    });

    testWidgets('a stale cursor asks to search again, never reloading on its own', (tester) async {
      final api = FakeApi(listings: [for (var i = 0; i < 25; i++) syntheticItem(i)]);
      await pumpApp(tester, api: api);
      api
        ..failStatus = 409
        ..failCode = 'search.stale_cursor'
        ..failTimes = 5;

      await _scrollTo(tester, find.text('Search again'));
      await tester.pumpAndSettle();
      List<String?> pages() => [
        for (final r in api.requests.where((r) => r.url.path == '/search/v1/listings')) r.url.queryParameters['cursor'],
      ];
      expect(pages(), [null, '20']);
      expect(find.text('The results changed while you were scrolling.'), findsOneWidget);

      api.failTimes = 0;
      await tester.tap(find.text('Search again'));
      await tester.pumpAndSettle();
      expect(pages().sublist(0, 3), [null, '20', null]);
    });

    testWidgets('pages that add nothing new stop loading on their own', (tester) async {
      final api = FakeApi(listings: [for (var i = 0; i < 25; i++) syntheticItem(i)])..repeatPages = true;
      await pumpApp(tester, api: api);
      await _scrollTo(tester, find.text('Show more rooms'));
      await tester.pumpAndSettle();
      final searches = api.requests.where((r) => r.url.path == '/search/v1/listings').length;
      expect(searches, 2);

      await tester.tap(find.text('Show more rooms'));
      await tester.pumpAndSettle();
      expect(api.requests.where((r) => r.url.path == '/search/v1/listings'), hasLength(3));
      expect(find.text('Show more rooms'), findsOneWidget);
    });

    testWidgets('a page that arrives after the filter changed is dropped', (tester) async {
      final api = FakeApi(listings: [for (var i = 0; i < 25; i++) syntheticItem(i)])
        ..holdLaterPages = Completer<void>();
      await pumpApp(tester, api: api);
      await _scrollTo(tester, find.byType(CircularProgressIndicator));
      expect(api.requests.last.url.queryParameters['cursor'], '20');

      // The person changes the order while page 2 of the old search is still on its way.
      await tester.scrollUntilVisible(
        find.text('Best match'),
        -300,
        scrollable: find.descendant(of: find.byType(ListView).first, matching: find.byType(Scrollable)).first,
      );
      await tester.tap(find.text('Best match'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Newest'));
      await tester.pump();
      api.holdLaterPages!.complete();
      api.holdLaterPages = null;
      await tester.pumpAndSettle();

      expect(api.searchBodies.last['sort'], 'latest');
      expect(api.requests.where((r) => r.url.queryParameters['cursor'] != null), hasLength(1));

      // Had the old page been kept, the list would already end; the new search asks for its own page 2.
      await _scrollTo(tester, find.text('That is all the rooms for this search.'));
      final later = api.requests.where((r) => r.url.queryParameters['cursor'] != null).toList();
      expect(later, hasLength(2));
      expect(api.searchBodies.last['sort'], 'latest');
    });

    testWidgets('pulling down searches again', (tester) async {
      final api = FakeApi(listings: [syntheticItem(1)]);
      await pumpApp(tester, api: api);
      await tester.fling(_inSearch(find.text('Synthetic room 1')), const Offset(0, 400), 1000);
      await tester.pumpAndSettle();
      expect(api.searchBodies, hasLength(2));
    });
  });

  group('near a postal code', () {
    Finder field() => find.byType(TextField);
    List<String> asked(FakeApi api) => [
      for (final r in api.requests)
        if (r.url.path == '/location/v1/search-points') r.body,
    ];

    Future<void> openTab(WidgetTester tester) async {
      await _openPicker(tester);
      await tester.tap(find.text('Postal code'));
      await tester.pumpAndSettle();
    }

    testWidgets('a complete code is looked up and searched, the nearest rooms first', (tester) async {
      final api = FakeApi(
        listings: [
          syntheticItem(1, changes: {'distanceFromPointM': 900}),
          syntheticItem(2, changes: {'distanceFromPointM': 1400}),
        ],
      );
      final store = MemoryRecentSearchStore();
      await pumpApp(tester, api: api, recentSearches: store, size: const Size(400, 2600));
      await openTab(tester);
      await _type(tester, field(), '56012');
      expect(asked(api), isEmpty);
      await _type(tester, field(), '560123');
      expect(asked(api), ['{"country":"SG","postalCode":"560123"}']);
      expect(find.text('Postal code (1)'), findsOneWidget);
      expect(find.text('Straight-line distance from 560123, approximate'), findsOneWidget);
      await tester.tap(find.text('Within 3 km'));
      await tester.pumpAndSettle(const Duration(milliseconds: 500));
      await tester.tap(find.byType(ShowRoomsButton));
      await tester.pumpAndSettle();

      expect(api.refused, isEmpty);
      expect(api.searchBodies.last['location'], {
        'point': {'lat': 1.301, 'lng': 103.812, 'radiusM': 3000, 'postalCode': '560123'},
      });
      expect(api.searchBodies.last['sort'], 'nearest_point');
      expect(find.text('Near 560123'), findsOneWidget);
      expect(find.text('About 900 m from 560123'), findsOneWidget);
      expect(find.text('About 1.4 km from 560123'), findsOneWidget);
      expect(find.text('Nearest to the postal code'), findsOneWidget);
      expect(store.text, contains('560123'));

      await tester.tap(find.text('Within 1 km').last);
      await tester.pumpAndSettle();
      expect(((api.searchBodies.last['location']! as Map)['point'] as Map)['radiusM'], 1000);
      expect(asked(api), hasLength(1));

      await tester.tap(find.byTooltip('Remove Near 560123'));
      await tester.pumpAndSettle();
      expect(api.searchBodies.last.containsKey('location'), isFalse);
      expect(api.searchBodies.last['sort'], 'best_match');
      expect(find.textContaining('from 560123'), findsNothing);
    });

    testWidgets('an unknown code and a lookup that is not available say so; it can be tried again', (tester) async {
      final api = FakeApi();
      await pumpApp(tester, api: api, size: const Size(400, 1200));
      await openTab(tester);
      await _type(tester, field(), '999999');
      expect(find.text('This postal code was not found. Check it and try again.'), findsOneWidget);
      await _type(tester, field(), '56012');
      expect(find.textContaining('was not found'), findsNothing);

      api
        ..failStatus = 503
        ..failCode = 'location.address_service_unavailable'
        ..failTimes = 1;
      await tester.enterText(field(), '560123');
      await tester.pumpAndSettle();
      expect(find.textContaining('Postal codes cannot be looked up right now.'), findsOneWidget);
      await tester.tap(find.byTooltip('Try again'));
      await tester.pumpAndSettle();
      expect(find.textContaining('cannot be looked up'), findsNothing);
      expect(find.text('Within 2 km'), findsOneWidget);
    });

    testWidgets('the search waits for a code on its way, also from another tab', (tester) async {
      final api = FakeApi(listings: [syntheticItem(1)])..holdPostal = Completer();
      await pumpApp(tester, api: api, size: const Size(400, 1200));
      await openTab(tester);
      await tester.enterText(field(), '560123');
      await tester.pump(const Duration(milliseconds: 500));
      bool enabled() => tester.widget<ShowRoomsButton>(find.byType(ShowRoomsButton)).enabled;
      expect(enabled(), isFalse);
      await tester.tap(find.text('Recent'));
      await tester.pump(const Duration(seconds: 1));
      api.holdPostal!.complete();
      await tester.pumpAndSettle(const Duration(milliseconds: 500));
      expect(enabled(), isTrue);
      await tester.tap(find.byType(ShowRoomsButton));
      await tester.pumpAndSettle();
      expect(api.searchBodies.last['sort'], 'nearest_point');
    });

    for (final locale in [const Locale('en'), _my]) {
      testWidgets('fits a small phone at double text size: $locale', (tester) async {
        final api = FakeApi(
          listings: [
            syntheticItem(1, changes: {'distanceFromPointM': 900}),
          ],
        );
        await pumpApp(tester, api: api, locale: locale, size: const Size(320, 640), textScale: 2);
        await tester.tap(find.byType(PlaceSearchBar));
        await tester.pumpAndSettle();
        await tester.tap(find.byType(Tab).at(2));
        await tester.pumpAndSettle();
        await _type(tester, field(), '999999');
        await _type(tester, field(), '560123');
        await tester.tap(find.byType(ShowRoomsButton));
        await tester.pumpAndSettle();
        expect(tester.takeException(), isNull);
      });
    }
  });

  group('MRT stations and lines', () {
    testWidgets('stations found by name are added with the default 1 km distance and can be removed', (tester) async {
      final api = FakeApi(listings: [syntheticItem(1)]);
      await pumpApp(tester, api: api, size: const Size(400, 1200));
      await _openPicker(tester);
      expect(find.byType(PlacePage), findsOneWidget);

      await _type(tester, find.byType(TextField), 'harb');
      expect(find.text('Interchange'), findsOneWidget);
      expect(find.text('SG4'), findsOneWidget);
      await tester.tap(find.text('Synthetic Harbourside'));
      await tester.pumpAndSettle();
      await tester.tap(find.byType(ShowRoomsButton));
      await tester.pumpAndSettle();

      expect(api.requests.where((r) => r.url.path == '/search/v1/transit/stations').single.url.queryParameters, {
        'q': 'harb',
        'country': 'SG',
        'limit': '10',
      });
      expect(api.searchBodies.last['location'], {
        'stations': [101],
        'maxDistanceM': 1000,
      });
      expect(find.text('Straight-line distance from the station'), findsOneWidget);

      await tester.ensureVisible(find.text('Any (up to 2 km)'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Any (up to 2 km)'));
      await tester.pumpAndSettle();
      expect(api.searchBodies.last['location'], {
        'stations': [101],
        'maxDistanceM': 2000,
      });

      await tester.ensureVisible(find.byTooltip('Remove Synthetic Harbourside'));
      await tester.pumpAndSettle();
      await tester.tap(find.byTooltip('Remove Synthetic Harbourside'));
      await tester.pumpAndSettle();
      expect(api.searchBodies.last.containsKey('location'), isFalse);
    });

    testWidgets('areas are chosen by region or town and search with OR beside stations', (tester) async {
      final api = FakeApi();
      await pumpApp(tester, api: api, size: const Size(400, 1200));
      await _openPicker(tester);
      await tester.tap(find.text('Areas'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Harbour Town'));
      await tester.tap(find.text('West Gate'));
      await tester.pump();
      // The whole region replaces its towns and shows them as included.
      await tester.tap(find.text('Synthetic Central'));
      await tester.pump();
      expect(find.text('Included in the region'), findsNWidgets(2));
      await tester.tap(find.byType(ShowRoomsButton));
      await tester.pumpAndSettle();
      expect(api.searchBodies.last['location'], {
        'areas': [1, 5],
      });
      expect(find.text('Straight-line distance from the station'), findsNothing);

      // Only areas are chosen: the page opens on them again.
      await _openPicker(tester);
      expect(find.text('Areas (2)'), findsOneWidget);
      await tester.tap(find.text('MRT'));
      await tester.pumpAndSettle();
      await _type(tester, find.byType(TextField), 'harb');
      await tester.tap(find.text('Synthetic Harbourside'));
      await tester.pumpAndSettle();
      await tester.tap(find.byType(ShowRoomsButton));
      await tester.pumpAndSettle();
      expect(api.searchBodies.last['location'], {
        'stations': [101],
        'maxDistanceM': 1000,
        'areas': [1, 5],
      });
      expect(find.text('Shows rooms near a chosen station or in a chosen area.'), findsOneWidget);

      await tester.tap(find.byTooltip('Remove Synthetic Central'));
      await tester.pumpAndSettle();
      expect((api.searchBodies.last['location']! as Map)['areas'], [5]);
    });

    testWidgets('a station can be found by its code, and closing without Done keeps the old choice', (tester) async {
      final api = FakeApi();
      await pumpApp(tester, api: api);
      await _openPicker(tester);
      await _type(tester, find.byType(TextField), 'SH2');
      expect(find.text('Synthetic Hillview'), findsOneWidget);
      await tester.tap(find.text('Synthetic Hillview'));
      await tester.pumpAndSettle();
      await tester.tap(find.byType(CloseButton));
      await tester.pumpAndSettle();

      expect(api.searchBodies, hasLength(1));
      expect(find.byTooltip('Remove Synthetic Hillview'), findsNothing);
    });

    testWidgets('whole lines can be chosen', (tester) async {
      final api = FakeApi();
      await pumpApp(tester, api: api);
      await _openPicker(tester);
      // The whole code is visible, not squeezed into a square.
      final code = tester.renderObject<RenderParagraph>(find.text('SHL'));
      expect(code.size.width, greaterThanOrEqualTo(code.getMaxIntrinsicWidth(double.infinity)));
      expect(api.requests.where((r) => r.url.path.endsWith('/directory')), isEmpty);
      await tester.tap(find.text('Synthetic Harbour Line'));
      await tester.pumpAndSettle();
      // A station chosen on its own is replaced by the whole line, which shows all as included.
      await tester.tap(find.text('Synthetic Hillview'));
      await tester.pumpAndSettle();
      expect(find.byTooltip('Remove Synthetic Hillview'), findsOneWidget);
      await tester.tap(find.text('All stations of this line'));
      await tester.pumpAndSettle();
      expect(find.byTooltip('Remove Synthetic Hillview'), findsNothing);
      final included = tester.widget<CheckboxListTile>(find.widgetWithText(CheckboxListTile, 'Synthetic Hillview'));
      expect((included.value, included.onChanged), (true, null));
      await tester.tap(find.byType(ShowRoomsButton));
      await tester.pumpAndSettle();

      expect(api.searchBodies.last['location'], {
        'lines': ['SHL'],
        'maxDistanceM': 1000,
      });
      expect(find.text('SHL line'), findsOneWidget);
    });

    testWidgets('nearest MRT order needs a station, and price order a price basis', (tester) async {
      final api = FakeApi();
      await pumpApp(tester, api: api);
      await tester.tap(find.text('Best match'));
      await tester.pumpAndSettle();
      expect(find.text('Choose a station first'), findsOneWidget);
      expect(find.text('Choose a price basis in Filters first'), findsNWidgets(2));
      await tester.tap(find.text('Lowest price'));
      await tester.pumpAndSettle();
      expect(api.searchBodies, hasLength(1));
      expect(api.refused, isEmpty);
    });

    testWidgets('no more than 10 lines can be chosen, and the picker says why', (tester) async {
      final api = FakeApi();
      await pumpApp(tester, api: api, size: const Size(400, 2400));
      await _openPicker(tester);
      for (final line in syntheticLines) {
        final name = (line['name']! as Map)['en']! as String;
        await tester.ensureVisible(find.text(name));
        await tester.tap(find.text(name));
        await tester.pumpAndSettle();
        final whole = find.widgetWithText(CheckboxListTile, 'All stations of this line');
        await tester.ensureVisible(whole);
        await tester.tap(whole);
        await tester.pump();
        // Closed again, so the next line has the only checkbox.
        await tester.tap(find.text(name));
        await tester.pumpAndSettle();
      }
      await tester.pumpAndSettle();
      expect(find.text('You can choose up to 30 stations and 10 lines.'), findsOneWidget);
      await tester.tap(find.byType(ShowRoomsButton));
      await tester.pumpAndSettle();
      expect((api.searchBodies.last['location']! as Map)['lines'], hasLength(10));
      expect(api.refused, isEmpty);
    });
  });

  group('filters', () {
    Future<void> openFilters(WidgetTester tester) async {
      await tester.tap(find.text('Filters'));
      await tester.pumpAndSettle();
      expect(find.byType(FiltersPage), findsOneWidget);
    }

    testWidgets('chosen filters are counted, then applied as one search', (tester) async {
      final api = FakeApi(listings: [syntheticItem(1)], count: 3);
      await pumpApp(tester, api: api, size: const Size(400, 2200));
      await openFilters(tester);

      await tester.tap(find.text('whole room'));
      await tester.pumpAndSettle();
      await _type(tester, find.widgetWithText(TextField, 'Minimum'), '700');
      await _type(tester, find.widgetWithText(TextField, 'Maximum'), '1200');
      await tester.tap(find.text('Master room'));
      await tester.tap(find.text('Deposit and agent fee'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('No agent fee'));
      await tester.pump(const Duration(milliseconds: 500));
      await tester.pumpAndSettle();
      expect(find.text('Show 3 rooms'), findsOneWidget);

      await tester.tap(find.text('Show 3 rooms'));
      await tester.pumpAndSettle();
      final body = api.searchBodies.last;
      expect(body['price'], {'basis': 'per_room', 'min': 700, 'max': 1200});
      expect(body['roomTypes'], ['master']);
      expect(body['noAgentFee'], isTrue);
      expect(find.text('Filters (3)'), findsOneWidget);
    });

    testWidgets('room facts, people, house rules and advertiser are sent, said in words and kept', (tester) async {
      final api = FakeApi(listings: [syntheticItem(1)], count: 1);
      await pumpApp(tester, api: api, size: const Size(400, 5000));
      await openFilters(tester);
      for (final title in ['Bathroom', 'Furnishing', 'Bed', 'People', 'House rules', 'Advertiser and photos']) {
        await tester.tap(find.text(title));
        await tester.pumpAndSettle();
      }

      for (final choice in ['Attached bathroom', 'Fully furnished', 'Queen bed', 'Owner']) {
        await tester.tap(find.text(choice));
        await tester.pump();
      }

      // Nobody's number can be checked yet (D-09), so this filter would find nothing.
      expect(find.text('Contact number confirmed'), findsNothing);
      await tester.tap(find.text('Only rooms with photos'));
      await tester.pump();
      await tester.tap(find.text('Couples welcome'));
      await tester.pump();
      // Smoking, visitors and pets have the same three answers, in this order.
      await tester.tap(find.widgetWithText(FilterChip, 'Not allowed').first);
      await tester.pump();
      await tester.tap(find.widgetWithText(FilterChip, 'Allowed').last);
      await tester.pump();
      await tester.tap(find.widgetWithText(ChoiceChip, 'No'));
      await tester.pumpAndSettle();
      // Open from the start and right below the room type: people overlooked it further down.
      double top(String text) => tester.getTopLeft(find.text(text)).dy;
      expect(top('Room type'), lessThan(top('For gender')));
      expect(top('For gender'), lessThan(top('Bathroom')));
      expect(find.text('Rooms for both are shown too.'), findsOneWidget);
      await tester.tap(find.widgetWithText(ChoiceChip, 'Female'));
      await tester.pumpAndSettle();
      await tester.tap(find.byType(ChoiceDropdown<int?>).first);
      await tester.pumpAndSettle();
      await tester.tap(find.text('2 people').last);
      await tester.pump(const Duration(milliseconds: 500));
      await tester.pumpAndSettle();

      expect(find.text('Smoking: Not allowed, Pets: Allowed, Owner lives there: No'), findsOneWidget);
      expect(find.text('People moving in: 2 people, Couples welcome'), findsOneWidget);
      expect(find.text('Owner, Only rooms with photos'), findsOneWidget);
      await tester.tap(find.byType(ShowRoomsButton));
      await tester.pumpAndSettle();
      expect(api.searchBodies.last, {
        'filterVersion': 1,
        'country': 'SG',
        'bathroomTypes': ['attached'],
        'furnishing': ['full'],
        'bedTypes': ['queen'],
        'smoking': ['not_allowed'],
        'pets': ['allowed'],
        'advertiserTypes': ['owner'],
        'groupSize': 2,
        'ownerStaying': 'no',
        'forGender': 'female',
        'couplesWelcome': true,
        'hasPhotos': true,
        'sort': 'best_match',
      });
      expect(find.text('Filters (11)'), findsOneWidget);
      expect(api.refused, isEmpty);
    });

    for (final said in [true, false]) {
      testWidgets('the ad page ${said ? 'shows' : 'leaves out'} couples, air-con and floor', (tester) async {
        final changes = {
          'floorLevel': 'high',
          'houseRules': {'couples': 'yes', 'aircon': 'limited_hours'},
        };
        final api = FakeApi(
          listings: [syntheticItem(1)],
          details: {listingId(1): syntheticDetail(1, changes: said ? changes : const {})},
        );
        await pumpApp(tester, api: api, size: const Size(400, 5000));
        await tester.tap(find.text('Synthetic room 1'));
        await tester.pumpAndSettle();
        expect(find.text('Cooking'), findsOneWidget);
        for (final text in ['Couples', 'Welcome', 'Air-con use', 'Certain hours only', 'Floor', 'High']) {
          expect(find.text(text), said ? findsOneWidget : findsNothing, reason: text);
        }
      });
    }

    testWidgets('a card says when a room is only for one gender, and nothing otherwise', (tester) async {
      Map<String, Object?> forGender(int n, String? value) {
        final item = syntheticItem(n);
        return {
          ...item,
          'houseRules': {...item['houseRules']! as Map<String, Object?>, 'forGender': ?value},
        };
      }

      await pumpApp(
        tester,
        api: FakeApi(
          listings: [forGender(1, 'female'), forGender(2, 'male'), forGender(3, 'both'), forGender(4, null)],
        ),
        size: const Size(400, 5000),
      );
      Finder on(int n, Pattern text) => find.descendant(
        of: find.ancestor(of: find.text('Synthetic room $n'), matching: find.byType(ListingCard)),
        matching: find.textContaining(text),
      );
      expect(on(1, 'Female only'), findsOneWidget);
      expect(on(2, 'Male only'), findsOneWidget);
      for (final n in [3, 4]) {
        expect(on(n, 'Synthetic room'), findsOneWidget);
        expect(on(n, RegExp('only|Both')), findsNothing);
      }
    });

    testWidgets('a filter saved earlier that asks for confirmed contacts can still be switched off', (tester) async {
      final api = FakeApi(listings: [syntheticItem(1)], count: 1);
      await pumpApp(tester, api: api, size: const Size(400, 3000));
      ProviderScope.containerOf(tester.element(find.byType(ListingCard).first))
          .read(searchFilterProvider.notifier)
          .apply(const SearchFilter(contactVerified: true));
      await tester.pumpAndSettle();
      expect(api.searchBodies.last['contactVerified'], isTrue);
      await tester.tap(find.text('Filters (1)'));
      await tester.pumpAndSettle();
      // A group in use is open.
      await tester.ensureVisible(find.widgetWithText(SwitchListTile, 'Contact number confirmed'));
      await tester.tap(find.widgetWithText(SwitchListTile, 'Contact number confirmed'));
      await tester.pump(const Duration(milliseconds: 500));
      await tester.pumpAndSettle();
      await tester.tap(find.byType(ShowRoomsButton));
      await tester.pumpAndSettle();
      expect(api.searchBodies.last.containsKey('contactVerified'), isFalse);
    });

    testWidgets('search words are sent, shown above the results, found again in the filters and removed', (
      tester,
    ) async {
      final api = FakeApi(listings: [syntheticItem(1)], count: 1);
      await pumpApp(tester, api: api, size: const Size(400, 2200));
      await openFilters(tester);
      await _type(tester, find.widgetWithText(TextField, 'Search words'), '  condo pool ');
      await tester.pump(const Duration(milliseconds: 500));
      await tester.pumpAndSettle();
      await tester.tap(find.byType(ShowRoomsButton));
      await tester.pumpAndSettle();
      expect(api.searchBodies.last['keywords'], 'condo pool');
      expect(find.text('Filters (1)'), findsOneWidget);
      expect(find.text('\u201Ccondo pool\u201D'), findsOneWidget);

      await tester.tap(find.text('Filters (1)'));
      await tester.pumpAndSettle();
      expect(find.widgetWithText(TextField, 'condo pool'), findsOneWidget);
      await tester.tap(find.text('Reset'));
      await tester.pumpAndSettle();
      expect(find.widgetWithText(TextField, 'condo pool'), findsNothing);
      await tester.tap(find.byType(CloseButton));
      await tester.pumpAndSettle();

      await tester.tap(find.byTooltip('Remove \u201Ccondo pool\u201D'));
      await tester.pumpAndSettle();
      expect(api.searchBodies.last.containsKey('keywords'), isFalse);
      expect(find.text('Filters'), findsOneWidget);
      expect(api.refused, isEmpty);
    });

    testWidgets('a minimum above the maximum is explained and cannot be applied', (tester) async {
      await pumpApp(tester, api: FakeApi(), size: const Size(400, 1600));
      await openFilters(tester);
      await tester.tap(find.text('per person'));
      await tester.pumpAndSettle();
      await _type(tester, find.widgetWithText(TextField, 'Minimum'), '900');
      await _type(tester, find.widgetWithText(TextField, 'Maximum'), '500');

      expect(find.text('The minimum is more than the maximum'), findsOneWidget);
      final button = tester.widget<FilledButton>(find.widgetWithText(FilledButton, 'Show rooms'));
      expect(button.onPressed, isNull);
    });

    testWidgets('closing the filters keeps the search as it was', (tester) async {
      final api = FakeApi();
      await pumpApp(tester, api: api);
      await openFilters(tester);
      await tester.tap(find.text('Master room'));
      await tester.tap(find.byType(CloseButton));
      await tester.pumpAndSettle();
      expect(api.searchBodies, hasLength(1));
      expect(find.text('Filters'), findsOneWidget);
    });

    testWidgets('a group in use says what was chosen and is open next time; reset clears it', (tester) async {
      await pumpApp(tester, api: FakeApi(), size: const Size(400, 2200));
      await openFilters(tester);
      expect(find.text('HDB'), findsNothing);
      await tester.tap(find.text('Property type'));
      await tester.pumpAndSettle();
      await tester.tap(find.widgetWithText(FilterChip, 'Condo'));
      await tester.pump();
      await tester.tap(find.widgetWithText(FilterChip, 'Landed house'));
      await tester.pump(const Duration(milliseconds: 500));
      await tester.pumpAndSettle();
      expect(find.text('Condo, Landed house'), findsOneWidget);
      expect(find.byIcon(Icons.check_circle), findsOneWidget);
      await tester.tap(find.byType(ShowRoomsButton));
      await tester.pumpAndSettle();

      await tester.tap(find.text('Filters (1)'));
      await tester.pumpAndSettle();
      expect(find.widgetWithText(FilterChip, 'Condo'), findsOneWidget);
      await tester.tap(find.text('Reset'));
      await tester.pump(const Duration(milliseconds: 500));
      await tester.pumpAndSettle();
      expect(find.byIcon(Icons.check_circle), findsNothing);
    });

    for (final locale in [const Locale('en'), _my]) {
      testWidgets('every group and an open line fit a small phone at double text size: $locale', (tester) async {
        final l10n = await stringsFor(locale);
        final handle = tester.ensureSemantics();
        await pumpApp(tester, api: FakeApi(), locale: locale, size: const Size(360, 10000), textScale: 2);
        await tester.tap(find.text(l10n.searchFilters));
        await tester.pumpAndSettle();
        for (final title in [
          l10n.filterDepositAndFee,
          l10n.filterArrangement,
          l10n.filterPropertyType,
          l10n.factBathroom,
          l10n.factFurnishing,
          l10n.factBed,
          l10n.filterPeople,
          l10n.factCooking,
          l10n.detailRules,
          l10n.wizardStepAmenities,
          l10n.filterMoveIn,
          l10n.filterAdvertiser,
        ]) {
          await tester.tap(find.text(title));
          await tester.pumpAndSettle();
        }
        expect(tester.takeException(), isNull);
        await expectLater(tester, meetsGuideline(androidTapTargetGuideline));
        await expectLater(tester, meetsGuideline(labeledTapTargetGuideline));
        await tester.tap(find.byType(CloseButton));
        await tester.pumpAndSettle();

        await tester.tap(find.text(l10n.placeSearchLabel));
        await tester.pumpAndSettle();
        await tester.tap(find.byType(ExpansionTile).first);
        await tester.pumpAndSettle();
        expect(find.text(l10n.stationWholeLine), findsOneWidget);
        expect(tester.takeException(), isNull);
        await expectLater(tester, meetsGuideline(androidTapTargetGuideline));
        await expectLater(tester, meetsGuideline(labeledTapTargetGuideline));
        handle.dispose();
      });
    }

    testWidgets('no results offers to clear the filters', (tester) async {
      final api = FakeApi();
      await pumpApp(tester, api: api, size: const Size(400, 2200));
      await openFilters(tester);
      await tester.tap(find.text('Cooking'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Light cooking'));
      await tester.pump(const Duration(milliseconds: 500));
      await tester.pumpAndSettle();
      await tester.tap(find.widgetWithText(FilledButton, 'No rooms match'));
      await tester.pumpAndSettle();
      expect(api.searchBodies.last['cooking'], ['light']);

      await tester.tap(find.text('Clear filters'));
      await tester.pumpAndSettle();
      expect(api.searchBodies.last.containsKey('cooking'), isFalse);
    });
  });

  group('listing detail', () {
    Future<FakeApi> openDetail(WidgetTester tester, {Locale locale = const Locale('en'), _FakeSharer? sharer}) async {
      final api = FakeApi(listings: [syntheticItem(1)], details: {listingId(1): syntheticDetail(1)});
      await pumpApp(
        tester,
        api: api,
        locale: locale,
        size: const Size(400, 2400),
        overrides: [if (sharer != null) sharerProvider.overrideWithValue(sharer)],
      );
      await tester.tap(find.byType(Card).first);
      await tester.pumpAndSettle();
      expect(find.byType(ListingDetailPage), findsOneWidget);
      return api;
    }

    testWidgets('shows every fact, "Not stated" for unknowns, and the station from the results', (tester) async {
      await openDetail(tester);
      expect(find.text(r'S$801 / month'), findsOneWidget);
      expect(find.text(r'S$800'), findsOneWidget);
      expect(find.text(r'About S$60 a month, paid separately'), findsOneWidget);
      expect(find.text('6 to 12 months'), findsOneWidget);
      expect(find.text('2 of 3'), findsOneWidget);
      expect(find.text('90.5 sq m'), findsOneWidget);
      expect(find.text('4-room flat'), findsOneWidget);
      expect(find.text('Not stated'), findsOneWidget);
      expect(find.text('About 450 m (straight line)'), findsOneWidget);
      expect(find.text('Synthetic Avenue 1'), findsOneWidget);
    });

    testWidgets('opens at once with what the results showed, and keeps the photo swiped to', (tester) async {
      final photos = [for (var i = 1; i <= 3; i++) '00000000-0000-7000-8000-00000000090$i'];
      final api = FakeApi(
        listings: [
          syntheticItem(1, changes: {'coverPhotoId': photos.first, 'photoIds': photos, 'photoCount': 3}),
        ],
        details: {
          listingId(1): syntheticDetail(
            1,
            changes: {
              'photos': [
                for (final id in photos) {'id': id},
              ],
            },
          ),
        },
      )..holdDetail = Completer<void>();
      await pumpApp(tester, api: api, size: const Size(400, 2400));
      await tester.tap(find.text('Synthetic room 1'));
      // The ring turns until the answer is there, so nothing settles.
      await tester.pump();
      await tester.pump(const Duration(seconds: 1));

      final page = find.byType(ListingDetailPage);
      Finder onPage(Finder finder) => find.descendant(of: page, matching: finder);
      expect(onPage(find.text(r'S$801 / month')), findsOneWidget);
      expect(onPage(find.text('Nearest MRT: Synthetic Harbourside')), findsOneWidget);
      expect(onPage(find.byType(CircularProgressIndicator)), findsOneWidget);
      expect(find.text('Contact the advertiser'), findsNothing);
      await tester.drag(onPage(find.byType(PageView)), const Offset(-400, 0));
      await tester.pump();
      await tester.pump(const Duration(seconds: 1));
      expect(onPage(find.text('2 / 3')), findsOneWidget);

      api.holdDetail!.complete();
      await tester.pumpAndSettle();
      expect(onPage(find.byType(CircularProgressIndicator)), findsNothing);
      expect(find.text('Contact the advertiser'), findsOneWidget);
      expect(onPage(find.text('2 / 3')), findsOneWidget);
      // The results knew the station already.
      expect(api.requests.where((r) => r.url.path == '/search/v1/listings/${listingId(1)}'), isEmpty);
    });

    testWidgets('an ad that ended meanwhile says so instead of what the results showed', (tester) async {
      final api = FakeApi(listings: [syntheticItem(1)])..gone.add(listingId(1));
      await pumpApp(tester, api: api);
      await tester.tap(find.byType(Card).first);
      await tester.pumpAndSettle();
      expect(find.text(r'S$801 / month'), findsNothing);
      expect(find.text('Back to results'), findsOneWidget);
    });

    testWidgets('opened from a link it names the nearest station; without one it still opens', (tester) async {
      for (final known in [true, false]) {
        final api = FakeApi(listings: [if (known) syntheticItem(1)], details: {listingId(1): syntheticDetail(1)});
        await pumpApp(tester, api: api, start: AppRoutes.listing(listingId(1)), size: const Size(400, 2400));
        expect(find.text('Nearest MRT: Synthetic Harbourside'), known ? findsOneWidget : findsNothing);
        expect(find.text('About 450 m (straight line)'), known ? findsOneWidget : findsNothing);
        expect(find.text('Contact the advertiser'), findsOneWidget);
        await tester.pumpWidget(const SizedBox());
      }
    });

    testWidgets('without internet an ad from the list shows what is known, and loads when tried again', (tester) async {
      final api = FakeApi(listings: [syntheticItem(1)], details: {listingId(1): syntheticDetail(1)})
        ..offlinePaths.add('/listings/v1/listings/${listingId(1)}');
      await pumpApp(tester, api: api, size: const Size(400, 2400));
      await tester.tap(find.byType(Card).first);
      await tester.pumpAndSettle();
      final page = find.byType(ListingDetailPage);
      expect(find.descendant(of: page, matching: find.text(r'S$801 / month')), findsOneWidget);
      expect(find.text('No connection'), findsOneWidget);
      api.offlinePaths.clear();
      await tester.tap(find.text('Try again'));
      await tester.pumpAndSettle();
      expect(find.text('No connection'), findsNothing);
      expect(find.text('Contact the advertiser'), findsOneWidget);
    });

    testWidgets('an ad that names only the town names its nearest station without a distance', (tester) async {
      final house = syntheticItem(1, changes: {'approximateLocation': null, 'propertyType': 'landed'});
      house['nearestStation'] = {...house['nearestStation']! as Map<String, Object?>, 'distanceM': null};
      final api = FakeApi(listings: [house], details: {listingId(1): syntheticDetail(1)});
      await pumpApp(tester, api: api, start: AppRoutes.listing(listingId(1)), size: const Size(400, 2400));
      expect(find.text('Nearest MRT: Synthetic Harbourside'), findsOneWidget);
      expect(find.byType(PlaceMap), findsOneWidget);
      expect(find.byType(DistanceLabel), findsNothing);
    });

    test('a result without a distance keeps its station, and its card says no distance', () {
      final json = syntheticItem(1);
      json['nearestStation'] = {...json['nearestStation']! as Map<String, Object?>, 'distanceM': null};
      final item = SearchResultItem.fromJson(json)!;
      expect(item.nearestStation!.stationId, 101);
      expect(item.nearestStation!.distanceM, isNull);
      final card = ResultCard.cardData(item, lookupAppLocalizations(const Locale('en')), 'en');
      expect(card.stationName, 'Synthetic Harbourside');
      expect(card.stationMeters, isNull);
    });

    testWidgets('without positions the nearest station opens in the browser, by its English name', (tester) async {
      final opened = <Uri>[];
      final old = syntheticItem(1, changes: {'approximateLocation': null});
      old['nearestStation'] = {...old['nearestStation']! as Map<String, Object?>}..remove('location');
      await pumpApp(
        tester,
        locale: const Locale('my'),
        api: FakeApi(listings: [old], details: {listingId(1): syntheticDetail(1)}),
        start: AppRoutes.listing(listingId(1)),
        size: const Size(400, 2400),
        overrides: [
          openWebPageProvider.overrideWithValue((page) async {
            opened.add(page);
            return true;
          }),
        ],
      );
      await tester.tap(find.text('မြေပုံတွင် ကြည့်ရန်'));
      await tester.pumpAndSettle();
      expect(opened.single.host, 'www.google.com');
      expect(opened.single.queryParameters, {
        'api': '1',
        'query': 'Synthetic Harbourside MRT Station (SH1/SG4) Singapore',
      });
    });

    testWidgets('shows similar rooms near the same station, without counting a search', (tester) async {
      final api = FakeApi(
        listings: [for (var i = 1; i <= 6; i++) syntheticItem(i)],
        details: {
          for (var i = 1; i <= 2; i++)
            listingId(i): syntheticDetail(
              i,
              changes: {
                'houseRules': {'forGender': 'female'},
              },
            ),
        },
      );
      await pumpApp(tester, api: api, start: AppRoutes.listing(listingId(1)), size: const Size(400, 6000));
      final asked = api.requests.singleWhere((r) => r.url.path == '/search/v1/listings');
      expect(asked.url.queryParameters, {'pageSize': '4', 'counted': 'false'});
      final body = api.searchBodies.single;
      expect((body['location']! as Map)['stations'], [101]);
      expect(body['price'], {'basis': 'per_room', 'min': 600, 'max': 1002});
      expect(body['forGender'], 'female');
      expect(find.text('Similar rooms'), findsOneWidget);
      expect(find.byType(ResultCard), findsNWidgets(3));
      expect(find.widgetWithText(ResultCard, 'Synthetic room 1'), findsNothing);

      await tester.tap(find.text('Synthetic room 2'));
      await tester.pumpAndSettle();
      expect(find.widgetWithText(ResultCard, 'Synthetic room 1'), findsOneWidget);
      await tester.tap(find.text('More rooms near Synthetic Harbourside').last);
      await tester.pumpAndSettle();
      expect(find.byType(SearchPage), findsOneWidget);
      expect(find.text('6 rooms'), findsOneWidget);
    });

    testWidgets('says nothing about similar rooms when there are none or the search fails', (tester) async {
      for (final offline in [false, true]) {
        final api = FakeApi(listings: [syntheticItem(1)], details: {listingId(1): syntheticDetail(1)});
        if (offline) {
          api.offlinePaths.add('/search/v1/listings');
        }

        await pumpApp(tester, api: api, start: AppRoutes.listing(listingId(1)), size: const Size(400, 6000));
        expect(api.searchBodies, hasLength(1));
        expect(find.text('Similar rooms'), findsNothing);
        expect(find.text('No connection'), findsNothing);
        await tester.pumpWidget(const SizedBox());
      }
    });

    testWidgets('a long description opens with "Read more"; a short one has no button', (tester) async {
      Future<void> open(String text) async {
        await pumpApp(
          tester,
          api: FakeApi(
            listings: [syntheticItem(1)],
            details: {
              listingId(1): syntheticDetail(
                1,
                changes: {
                  'description': {'en': text, 'my': null},
                },
              ),
            },
          ),
          size: const Size(400, 3000),
        );
        await tester.tap(find.byType(Card).first);
        await tester.pumpAndSettle();
      }

      final long = List.filled(60, 'A synthetic sentence.').join(' ');
      await open(long);
      final closed = tester.getSize(find.text(long)).height;
      await tester.tap(find.text('Read more'));
      await tester.pumpAndSettle();
      expect(tester.getSize(find.text(long)).height, greaterThan(closed));
      expect(find.text('Show less'), findsOneWidget);

      await tester.pumpWidget(const SizedBox());
      await open('Short.');
      expect(find.text('Read more'), findsNothing);
    });

    testWidgets('with several rooms each states its own type and bathroom', (tester) async {
      final rooms = syntheticDetail(1)['rooms']! as List;
      await pumpApp(
        tester,
        api: FakeApi(
          listings: [syntheticItem(1)],
          details: {
            listingId(1): syntheticDetail(
              1,
              changes: {
                'rooms': [rooms.first, rooms.first],
              },
            ),
          },
        ),
        size: const Size(400, 3000),
      );
      await tester.tap(find.byType(Card).first);
      await tester.pumpAndSettle();
      expect(find.bySemanticsLabel('Room type: Common room'), findsNWidgets(2));
      expect(find.bySemanticsLabel('Bathroom: Shared bathroom'), findsNWidgets(2));
    });

    testWidgets('several photos say which one is shown; a single photo needs no counter', (tester) async {
      String id(int n) => '00000000-0000-7000-8000-0000000000c$n';
      Future<void> open(int photos) async {
        await pumpApp(
          tester,
          api: FakeApi(
            listings: [syntheticItem(1)],
            details: {
              listingId(1): syntheticDetail(
                1,
                changes: {
                  'photos': [
                    for (var i = 1; i <= photos; i++) {'id': id(i)},
                  ],
                },
              ),
            },
          ),
          size: const Size(400, 2400),
        );
        await tester.tap(find.byType(Card).first);
        await tester.pumpAndSettle();
      }

      await open(3);
      expect(find.text('1 / 3'), findsOneWidget);
      expect(find.bySemanticsLabel('Photo 1 (1 / 3)'), findsOneWidget);
      await tester.drag(find.byType(PageView), const Offset(-300, 0));
      await tester.pumpAndSettle();
      expect(find.text('2 / 3'), findsOneWidget);

      await tester.pumpWidget(const SizedBox());
      await open(1);
      expect(find.byType(ListingPhoto), findsOneWidget);
      expect(find.textContaining('1 / 1'), findsNothing);
    });

    group('large photos', () {
      Future<void> openLarge(WidgetTester tester, {int photos = 3}) async {
        await pumpApp(
          tester,
          api: FakeApi(
            listings: [syntheticItem(1)],
            details: {
              listingId(1): syntheticDetail(
                1,
                changes: {
                  'photos': [
                    for (var i = 1; i <= photos; i++) {'id': '00000000-0000-7000-8000-0000000000c$i'},
                  ],
                },
              ),
            },
          ),
          size: const Size(400, 900),
        );
        await tester.tap(find.byType(Card).first);
        await tester.pumpAndSettle();
        await tester.tap(find.byTooltip('Show photo 1 large'));
        await tester.pumpAndSettle();
        expect(find.byType(PhotoViewer), findsOneWidget);
      }

      Finder zoomed() => find.ancestor(of: find.byType(ListingPhoto).first, matching: find.byType(Transform));

      double scale(WidgetTester tester) => tester.widget<Transform>(zoomed().first).transform.getMaxScaleOnAxis();

      Future<void> doubleTap(WidgetTester tester) async {
        await tester.tap(find.byType(PageView));
        await tester.pump(const Duration(milliseconds: 100));
        await tester.tap(find.byType(PageView));
        await tester.pumpAndSettle();
      }

      testWidgets('only the icon opens them; swiping stops at the last, and closing keeps the photo', (tester) async {
        await openLarge(tester);
        for (var i = 0; i < 4; i++) {
          await tester.fling(find.byType(PageView), const Offset(-300, 0), 1000);
          await tester.pumpAndSettle();
        }
        expect(find.text('3 / 3'), findsOneWidget);
        expect(find.bySemanticsLabel('Photo 3 (3 / 3)'), findsOneWidget);
        // Until the large photo is there (never in a test), the size that is already on the page.
        final photos = tester.widgetList<ListingPhoto>(find.byType(ListingPhoto));
        expect(
          [for (final photo in photos) (photo.size, photo.fit)],
          [(PhotoSize.large, BoxFit.contain), (PhotoSize.medium, BoxFit.contain)],
        );

        await tester.tap(find.byType(CloseButton));
        await tester.pumpAndSettle();
        expect(find.byType(PhotoViewer), findsNothing);
        expect(find.text('3 / 3'), findsOneWidget);
        expect(find.byTooltip('Show photo 3 large'), findsOneWidget);

        await tester.tap(find.byType(PageView));
        await tester.pumpAndSettle();
        expect(find.byType(PhotoViewer), findsNothing);
      });

      testWidgets('the phone\'s back button closes them and keeps the photo', (tester) async {
        await openLarge(tester);
        await tester.fling(find.byType(PageView), const Offset(-300, 0), 1000);
        await tester.pumpAndSettle();
        await tester.binding.handlePopRoute();
        await tester.pumpAndSettle();
        expect(find.byType(PhotoViewer), findsNothing);
        expect(find.text('2 / 3'), findsOneWidget);
      });

      testWidgets('a double tap zooms in and out; a zoomed photo moves instead of turning the page', (tester) async {
        await openLarge(tester);
        await doubleTap(tester);
        expect(scale(tester), closeTo(2.5, 0.01));
        await tester.fling(find.byType(PageView), const Offset(-300, 0), 1000);
        await tester.pumpAndSettle();
        expect(find.text('1 / 3'), findsOneWidget);

        await doubleTap(tester);
        expect(scale(tester), closeTo(1, 0.01));
        await tester.fling(find.byType(PageView), const Offset(-300, 0), 1000);
        await tester.pumpAndSettle();
        expect(find.text('2 / 3'), findsOneWidget);
      });

      testWidgets('a quick swipe with few, large steps turns the page, as on a phone', (tester) async {
        await openLarge(tester);
        final finger = await tester.startGesture(tester.getCenter(find.byType(PageView)) + const Offset(120, 0));
        for (var i = 1; i <= 3; i++) {
          await finger.moveBy(const Offset(-80, 0), timeStamp: Duration(milliseconds: 16 * i));
          await tester.pump(const Duration(milliseconds: 16));
        }
        await finger.up(timeStamp: const Duration(milliseconds: 50));
        await tester.pumpAndSettle();
        expect(find.text('2 / 3'), findsOneWidget);
      });

      testWidgets('two fingers zoom without turning the page', (tester) async {
        await openLarge(tester);
        final middle = tester.getCenter(find.byType(PageView));
        final one = await tester.startGesture(middle - const Offset(20, 0), pointer: 7);
        final two = await tester.startGesture(middle + const Offset(20, 0), pointer: 8);
        await tester.pump();
        for (var i = 0; i < 6; i++) {
          await one.moveBy(const Offset(-15, 0));
          await two.moveBy(const Offset(15, 0));
          await tester.pump();
        }
        await one.up();
        await two.up();
        await tester.pumpAndSettle();
        expect(scale(tester), greaterThan(1.5));
        expect(find.text('1 / 3'), findsOneWidget);
      });

      testWidgets('buttons are large enough, named and readable, on the page and on black', (tester) async {
        await openLarge(tester);
        Future<void> check() async {
          await expectLater(tester, meetsGuideline(androidTapTargetGuideline));
          await expectLater(tester, meetsGuideline(iOSTapTargetGuideline));
          await expectLater(tester, meetsGuideline(labeledTapTargetGuideline));
          await expectLater(tester, meetsGuideline(textContrastGuideline));
        }

        await check();
        await tester.tap(find.byType(CloseButton));
        await tester.pumpAndSettle();
        await check();
      });

      testWidgets('a single photo has the icon but no counter', (tester) async {
        await openLarge(tester, photos: 1);
        expect(find.textContaining('1 / 1'), findsNothing);
        expect(find.bySemanticsLabel('Photo 1'), findsOneWidget);
      });
    });

    testWidgets('of a landed house only the town is shown', (tester) async {
      for (final (locale, town) in [(const Locale('en'), 'Synthetic Town'), (_my, 'ဆင်သက်တစ် မြို့')]) {
        final api = FakeApi(
          listings: [syntheticItem(1)],
          details: {
            listingId(1): syntheticDetail(
              1,
              changes: {
                'propertyType': 'landed',
                'address': {
                  'street': null,
                  'building': null,
                  'town': {'en': 'Synthetic Town', 'my': 'ဆင်သက်တစ် မြို့'},
                },
              },
            ),
          },
        );
        await pumpApp(
          tester,
          api: api,
          locale: locale,
          start: AppRoutes.listing(listingId(1)),
          size: const Size(400, 4000),
        );
        expect(find.text(town), findsOneWidget);
        expect(find.textContaining('Synthetic Avenue'), findsNothing);
        await tester.pumpWidget(const SizedBox());
      }
    });

    testWidgets('never shows the block, postal code or coordinates', (tester) async {
      await openDetail(tester);
      expect(find.textContaining('999'), findsNothing);
      expect(find.textContaining('103.8'), findsNothing);
    });

    testWidgets('without the website set up, shares the title, price and basis only; contact opens the sheet', (
      tester,
    ) async {
      final sharer = _FakeSharer();
      await openDetail(tester, sharer: sharer);
      await tester.tap(find.text('Share'));
      await tester.pumpAndSettle();
      expect(sharer.shared.single, r'Synthetic room 1, S$801 a month (whole room)');

      await tester.tap(find.text('Contact the advertiser'));
      await tester.pumpAndSettle();
      expect(find.text('Sign in to message the advertiser or see their contact details.'), findsOneWidget);
    });

    for (final (locale, scale) in [(const Locale('en'), 1.0), (const Locale('en'), 1.35), (_my, 1.0), (_my, 1.35)]) {
      testWidgets('the words of the contact button keep clear of its edge: $locale $scale', (tester) async {
        await pumpApp(
          tester,
          api: FakeApi(listings: [syntheticItem(1)], details: {listingId(1): syntheticDetail(1)}),
          locale: locale,
          textScale: scale,
          size: const Size(360, 680),
        );
        await tester.tapAt(tester.getTopLeft(find.byType(ListingCard).first) + const Offset(60, 40));
        await tester.pumpAndSettle();
        final strings = await stringsFor(locale);
        final words = find.text(strings.detailContact);
        final button = find.ancestor(of: words, matching: find.byType(FilledButton));
        final (inner, outer) = (tester.getRect(words), tester.getRect(button));
        expect(inner.top - outer.top, greaterThanOrEqualTo(8));
        expect(outer.bottom - inner.bottom, greaterThanOrEqualTo(8));
        expect(tester.takeException(), isNull);
      });
    }

    testWidgets('a rented or removed listing says it is no longer available', (tester) async {
      final api = FakeApi(listings: [syntheticItem(1)])..gone.add(listingId(1));
      await pumpApp(tester, api: api);
      await tester.tap(find.byType(Card).first);
      await tester.pumpAndSettle();
      expect(find.text('This room is no longer available'), findsOneWidget);

      await tester.tap(find.text('Back to results'));
      await tester.pumpAndSettle();
      expect(find.text('Synthetic room 1'), findsOneWidget);
    });

    testWidgets('a listing that is not public is "not found"', (tester) async {
      await pumpApp(tester, api: FakeApi(listings: [syntheticItem(1)]));
      await tester.tap(find.byType(Card).first);
      await tester.pumpAndSettle();
      expect(find.text('Room not found'), findsOneWidget);
    });

    testWidgets('Myanmar shows the Myanmar title, and English where Myanmar is missing', (tester) async {
      final my = await stringsFor(_my);
      await openDetail(tester, locale: _my);
      expect(find.text('ဆင်သက်တစ် အခန်း 1'), findsWidgets);
      expect(find.text('A synthetic description for tests.'), findsOneWidget);
      expect(find.text(my.noPhoto), findsOneWidget);
      await tester.scrollUntilVisible(find.text(my.notStated), 200, scrollable: find.byType(Scrollable).first);
      expect(find.text(my.notStated), findsOneWidget);
      expect(tester.takeException(), isNull);
    });
  });

  group('accessibility (NFR-ACC-01)', () {
    for (final locale in [const Locale('en'), _my]) {
      for (final mode in [ThemeMode.light, ThemeMode.dark]) {
        testWidgets('results and detail: ${locale.languageCode} ${mode.name}', (tester) async {
          final handle = tester.ensureSemantics();
          try {
            final api = FakeApi(listings: [syntheticItem(1)], details: {listingId(1): syntheticDetail(1)});
            await pumpApp(tester, api: api, locale: locale, themeMode: mode, size: const Size(400, 2400));
            await expectLater(tester, meetsGuideline(androidTapTargetGuideline));
            await expectLater(tester, meetsGuideline(labeledTapTargetGuideline));
            await expectLater(tester, meetsGuideline(textContrastGuideline));

            await tester.tap(find.byType(Card).first);
            await tester.pumpAndSettle();
            await expectLater(tester, meetsGuideline(androidTapTargetGuideline));
            await expectLater(tester, meetsGuideline(labeledTapTargetGuideline));
            await expectLater(tester, meetsGuideline(textContrastGuideline));
          } finally {
            handle.dispose();
          }
        });
      }
    }

    testWidgets('"Reset" fits into the bar of the filters with the largest text', (tester) async {
      await pumpApp(tester, locale: _my, textScale: 3.1, size: const Size(400, 680), start: AppRoutes.searchFilters);
      final reset = find.text((await stringsFor(_my)).filtersReset);
      final (words, bar) = (tester.getRect(reset), tester.getRect(find.byType(AppBar)));
      // The real size of the text, not only of the space it was given.
      final needed = tester.renderObject<RenderParagraph>(reset);
      expect(needed.size.height, greaterThanOrEqualTo(needed.getMaxIntrinsicHeight(double.infinity)));
      expect(words.top, greaterThanOrEqualTo(bar.top));
      expect(words.bottom, lessThanOrEqualTo(bar.bottom));
      expect(tester.takeException(), isNull);
    });

    testWidgets('the filters at double text size in Myanmar do not overflow', (tester) async {
      await pumpApp(tester, api: FakeApi(), locale: _my, textScale: 2, size: const Size(400, 800));
      final my = await stringsFor(_my);
      await tester.tap(find.text(my.searchFilters));
      await tester.pumpAndSettle();
      expect(tester.takeException(), isNull);
      await tester.drag(find.byType(SingleChildScrollView).last, const Offset(0, -3000));
      await tester.pumpAndSettle();
      expect(tester.takeException(), isNull);
    });
  });
}
