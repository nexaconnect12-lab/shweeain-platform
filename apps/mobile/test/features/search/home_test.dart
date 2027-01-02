import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shweeain_mobile/core/routing/app_routes.dart';
import 'package:shweeain_mobile/core/widgets/listing_card.dart';
import 'package:shweeain_mobile/core/widgets/price_label.dart';
import 'package:shweeain_mobile/features/search/data/recent_search_store.dart';
import 'package:shweeain_mobile/features/search/data/room_store.dart';
import 'package:shweeain_mobile/features/search/data/search_filter.dart';
import 'package:shweeain_mobile/features/search/ui/filters_page.dart';
import 'package:shweeain_mobile/features/search/ui/home_page.dart';
import 'package:shweeain_mobile/features/search/ui/search_page.dart';

import '../../helpers/fake_api.dart';
import '../../helpers/fake_auth.dart';
import '../../helpers/test_app.dart';

class _Rooms implements RoomStore {
  ({DateTime at, List<Object?> items})? kept;

  @override
  Duration get keep => const Duration(days: 3);

  @override
  Future<({DateTime at, List<Object?> items})?> read() async => kept;

  @override
  Future<void> write(List<Object?> items) async => kept = (at: DateTime(2027, 1, 2, 9, 30), items: items);

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

const _hillview = SelectedStation(id: 102, nameEn: 'Synthetic Hillview', nameMy: null);

void main() {
  Future<void> tap(WidgetTester tester, Finder finder) async {
    await tester.ensureVisible(finder);
    await tester.tap(finder);
    await tester.pumpAndSettle();
  }

  Future<MemoryRecentSearchStore> stored(List<SearchFilter> searches) async {
    final store = MemoryRecentSearchStore();
    await store.write(searches);
    return store;
  }

  group('home page', () {
    testWidgets('shows the five newest rooms, and all of them in that order', (tester) async {
      final api = FakeApi(listings: [for (var i = 1; i <= 8; i++) syntheticItem(i)]);
      await pumpApp(tester, api: api, start: AppRoutes.search, size: const Size(400, 4000));
      expect(api.searchBodies.single['sort'], 'latest');
      expect(find.byType(ListingCard), findsNWidgets(HomePage.newestShown));
      expect(find.text('Continue your search'), findsNothing);

      await tap(tester, find.text('See all rooms'));
      expect(find.byType(SearchPage), findsOneWidget);
      expect(api.searchBodies.last['sort'], 'latest');
      expect(find.text('8 rooms'), findsOneWidget);
      // Nothing was chosen: nothing to continue.
      await tester.pageBack();
      await tester.pumpAndSettle();
      expect(find.byType(HomePage), findsOneWidget);
      expect(find.text('Continue your search'), findsNothing);
    });

    testWidgets('a failure can be tried again', (tester) async {
      final api = FakeApi(listings: [syntheticItem(1)])
        ..failStatus = 500
        ..failTimes = 1;
      await pumpApp(tester, api: api, start: AppRoutes.search);
      expect(find.text('Something went wrong'), findsOneWidget);
      await tap(tester, find.text('Try again'));
      expect(find.byType(ListingCard), findsOneWidget);
    });

    testWidgets('without internet the last rooms stand there with their time, until there is a connection', (
      tester,
    ) async {
      final rooms = _Rooms();
      final overrides = [roomStoreProvider.overrideWithValue(rooms)];
      Future<void> start(FakeApi api) =>
          pumpApp(tester, api: api, start: AppRoutes.search, size: const Size(400, 4000), overrides: overrides);

      await start(FakeApi(listings: [for (var i = 1; i <= 12; i++) syntheticItem(i)]));
      expect(rooms.kept!.items, hasLength(10));
      expect(find.textContaining('No connection'), findsNothing);
      await tester.pumpWidget(const SizedBox());

      final api = FakeApi(listings: [syntheticItem(20)])..offline = true;
      await start(api);
      expect(find.textContaining('These rooms are from Jan 2, 2027, 09:30'), findsOneWidget);
      expect(find.text('Synthetic room 1'), findsOneWidget);
      expect(find.text('See all rooms'), findsNothing);

      api.offline = false;
      await tap(tester, find.text('Try again'));
      expect(find.textContaining('No connection'), findsNothing);
      expect(find.text('Synthetic room 20'), findsOneWidget);
      expect(find.text('Synthetic room 1'), findsNothing);
      await tester.pumpWidget(const SizedBox());

      // A fault of the server is not "no connection".
      await start(
        FakeApi()
          ..failStatus = 500
          ..failTimes = 1,
      );
      expect(find.text('Something went wrong'), findsOneWidget);
    });

    testWidgets('a search from the bar is there to continue, and a new one starts empty', (tester) async {
      final api = FakeApi(listings: [syntheticItem(1)]);
      final store = MemoryRecentSearchStore();
      await pumpApp(tester, api: api, start: AppRoutes.search, recentSearches: store, size: const Size(400, 1600));
      await tap(tester, find.text('MRT station, area or postal code'));
      await tap(tester, find.text('Synthetic Harbour Line'));
      await tap(tester, find.text('All stations of this line'));
      await tap(tester, find.byType(ShowRoomsButton));
      expect(find.byType(SearchPage), findsOneWidget);

      await tester.pageBack();
      await tester.pumpAndSettle();
      expect(find.text('Continue your search'), findsOneWidget);
      expect(find.text('SHL line'), findsOneWidget);
      expect(store.text, contains('SHL'));

      await tap(tester, find.text('MRT station, area or postal code'));
      expect(find.text('MRT (1)'), findsNothing);
      await tap(tester, find.byType(CloseButton));
      await tap(tester, find.text('SHL line'));
      expect(api.searchBodies.last['location'], {
        'lines': ['SHL'],
        'maxDistanceM': 1000,
      });
    });

    testWidgets('earlier searches keep names and filters, and can be cleared', (tester) async {
      final store = await stored([
        SearchFilter(
          stations: {_hillview},
          maxDistanceM: 500,
          priceBasis: PriceBasis.perPerson,
          priceMax: 500,
          noAgentFee: true,
        ),
      ]);
      final api = FakeApi();
      await pumpApp(tester, api: api, start: AppRoutes.search, recentSearches: store);
      expect(find.text('Synthetic Hillview'), findsOneWidget);
      expect(find.text(r'per person up to S$500, Filters (2)'), findsOneWidget);

      await tap(tester, find.text('Clear'));
      expect(find.text('Synthetic Hillview'), findsNothing);
      expect(await store.read(), isEmpty);
    });

    testWidgets('signing out forgets the searches', (tester) async {
      final store = await stored([
        SearchFilter(stations: {_hillview}),
      ]);
      await pumpApp(
        tester,
        start: AppRoutes.search,
        recentSearches: store,
        tokenStore: MemoryTokenStore(refreshToken: 'stored'),
        size: const Size(400, 3000),
      );
      expect(find.text('Synthetic Hillview'), findsOneWidget);
      await tap(tester, find.descendant(of: find.byType(NavigationBar), matching: find.text('Account')));
      await tap(tester, find.text('Sign out'));
      expect(await store.read(), hasLength(1));
      await tap(tester, find.text('Sign out').last);
      expect(await store.read(), isEmpty);
    });

    testWidgets('saved and recent searches open from the page for choosing a place', (tester) async {
      final api = FakeApi();
      api.alerts.searches.add({
        'id': '00000000-0000-7000-a000-0000000000ff',
        'name': 'Near work',
        'filter': {
          'filterVersion': 1,
          'country': 'SG',
          'location': {
            'areas': [5],
          },
        },
        'frequency': 'daily',
        'alertsEnabled': true,
      });
      await pumpApp(
        tester,
        api: api,
        start: AppRoutes.search,
        recentSearches: await stored([
          SearchFilter(stations: {_hillview}),
        ]),
        tokenStore: MemoryTokenStore(refreshToken: 'stored'),
      );
      await tap(tester, find.text('MRT station, area or postal code'));
      await tap(tester, find.text('Recent'));
      expect(find.text('Synthetic Hillview'), findsOneWidget);
      expect(find.text('West Gate'), findsOneWidget);
      await tap(tester, find.text('Near work'));
      expect(find.byType(SearchPage), findsOneWidget);
      expect(api.searchBodies.last['location'], {
        'areas': [5],
      });
    });

    testWidgets('areas are found by name, a region with all its towns', (tester) async {
      await pumpApp(tester, start: AppRoutes.search, size: const Size(400, 1600));
      await tap(tester, find.text('MRT station, area or postal code'));
      await tap(tester, find.text('Areas'));
      await tester.enterText(find.byType(TextField), 'harbour');
      await tester.pump();
      expect(find.text('Harbour Town'), findsOneWidget);
      expect(find.text('Synthetic Central'), findsOneWidget);
      expect(find.text('Central Town'), findsNothing);
      expect(find.text('West Gate'), findsNothing);
      await tester.enterText(find.byType(TextField), 'synthetic central');
      await tester.pump();
      expect(find.text('Central Town'), findsOneWidget);
      await tester.enterText(find.byType(TextField), 'xyz');
      await tester.pump();
      expect(find.text('No region or town with this name.'), findsOneWidget);
    });
  });

  group('stored searches', () {
    test('a passed move-in date is dropped, a later one kept', () {
      final text = RecentSearchCodec.encode([
        SearchFilter(lines: const {'SHL'}, moveIn: DateTime(2027, 1, 10)),
      ]);
      expect(RecentSearchCodec.decode(text, now: DateTime(2027, 1, 10, 15)).single.moveIn, DateTime(2027, 1, 10));
      final later = RecentSearchCodec.decode(text, now: DateTime(2027, 1, 11)).single;
      expect(later.moveIn, isNull);
      expect(later.lines, {'SHL'});
    });

    test('unreadable content is no search', () {
      for (final text in [null, '', 'x', '{}', '[1]', '[{"filter":3}]']) {
        expect(RecentSearchCodec.decode(text), isEmpty, reason: '$text');
      }
    });
  });
}
