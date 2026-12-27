import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shweeain_mobile/core/routing/app_routes.dart';
import 'package:shweeain_mobile/features/saved/data/saved_models.dart';

import '../../helpers/fake_api.dart';
import '../../helpers/fake_auth.dart';
import '../../helpers/test_app.dart';

const _draft = '00000000-0000-7000-8000-00000000aaaa';

void main() {
  Future<void> goTo(WidgetTester tester, String location) async {
    GoRouter.of(tester.element(find.byType(Scaffold).first)).go(location);
    await tester.pumpAndSettle();
  }

  Finder chip(String label) => find.widgetWithText(FilterChip, label);

  Future<FakeApi> openStep(WidgetTester tester, {List<int>? chosen}) async {
    final api = FakeApi();
    api.profile
      ..advertiserType = 'owner'
      ..acceptedVersion = 1;
    api.post.drafts[_draft] = {
      'id': _draft,
      'version': 1,
      'data': {
        'step': 5,
        if (chosen != null) 'offer': {'amenityIds': chosen},
      },
      'unit': null,
    };
    await pumpApp(
      tester,
      api: api,
      size: const Size(400, 2000),
      tokenStore: MemoryTokenStore(refreshToken: 'stored'),
    );
    await goTo(tester, AppRoutes.draft(_draft));
    return api;
  }

  Object? savedIds(FakeApi api) {
    final put = api.requests.lastWhere((r) => r.method == 'PUT');
    return (((jsonDecode(put.body) as Map)['data'] as Map)['offer'] as Map?)?['amenityIds'];
  }

  group('Ad form', () {
    testWidgets('amenities are ticked by group, saved with the draft and can be skipped', (tester) async {
      final api = await openStep(tester);
      expect(find.text('In the room'), findsOneWidget);
      expect(find.text('In the home'), findsOneWidget);
      expect(chip('Old heater'), findsNothing);
      expect(find.widgetWithText(FilledButton, 'Next'), findsOneWidget);

      await tester.tap(chip('Wi-Fi'));
      await tester.pump();
      await tester.tap(chip('Air conditioning'));
      await tester.pump(const Duration(seconds: 5));
      await tester.pumpAndSettle();
      expect(savedIds(api), [3, 6]);

      await tester.tap(chip('Wi-Fi'));
      await tester.pump();
      await tester.tap(chip('Air conditioning'));
      await tester.pump(const Duration(seconds: 5));
      await tester.pumpAndSettle();
      expect(savedIds(api), isNull); // unanswered, not an empty "none"
    });

    testWidgets('one that is no longer offered can be removed', (tester) async {
      final api = await openStep(tester, chosen: [6, 9]);
      await tester.tap(chip('Old heater (no longer offered)'));
      await tester.pump(const Duration(seconds: 5));
      await tester.pumpAndSettle();
      expect(savedIds(api), [6]);
      expect(find.textContaining('Old heater'), findsNothing);
    });

    testWidgets('when the list cannot be loaded, trying again shows it', (tester) async {
      final api = FakeApi()..offlinePaths.add('/listings/v1/amenities');
      await pumpApp(tester, api: api, size: const Size(400, 2600));
      await goTo(tester, AppRoutes.searchFilters);
      await tester.tap(find.text('Amenities'));
      await tester.pumpAndSettle();
      expect(find.text('The amenities could not be loaded.'), findsOneWidget);

      api.offlinePaths.clear();
      await tester.tap(find.text('Try again'));
      await tester.pumpAndSettle();
      expect(chip('Wi-Fi'), findsOneWidget);
    });
  });

  group('Ad page', () {
    Future<void> open(WidgetTester tester, List<int> ids, {Locale locale = const Locale('en')}) async {
      await pumpApp(
        tester,
        api: FakeApi(
          details: {
            listingId(1): syntheticDetail(1, changes: {'amenityIds': ids}),
          },
        ),
        size: const Size(400, 3000),
        locale: locale,
      );
      await goTo(tester, AppRoutes.listing(listingId(1)));
    }

    testWidgets('names the amenities by group, hidden ones too', (tester) async {
      await open(tester, [9, 3, 7]);
      expect(find.text('Air conditioning, Old heater'), findsOneWidget);
      expect(find.text('Washing machine'), findsOneWidget);
      expect(find.text('Wi-Fi'), findsNothing); // not stated is never shown as "no"
      expect(find.text('Ask the advertiser about anything not listed here.'), findsOneWidget);
    });

    testWidgets('in Myanmar, with the English name where there is no Myanmar one', (tester) async {
      await open(tester, [3, 7], locale: const Locale('my'));
      expect(find.text('အဲကွန်း'), findsOneWidget);
      expect(find.text('Washing machine'), findsOneWidget);
    });
  });

  testWidgets('the filter sends the chosen amenities and reset clears them', (tester) async {
    final api = FakeApi(listings: [syntheticItem(1)]);
    await pumpApp(tester, api: api, size: const Size(400, 2600));
    await tester.tap(find.text('Filters'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Amenities'));
    await tester.pumpAndSettle();
    await tester.tap(chip('Washing machine'));
    await tester.pump();
    await tester.tap(chip('Air conditioning'));
    await tester.pump(const Duration(seconds: 1));
    await tester.pumpAndSettle();
    await tester.tap(find.byType(FilledButton));
    await tester.pumpAndSettle();
    expect(api.searchBodies.last['requiredAmenities'], [3, 7]);

    await tester.tap(find.textContaining('Filters'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Reset'));
    await tester.pump(const Duration(seconds: 1));
    await tester.pumpAndSettle();
    await tester.tap(find.byType(FilledButton));
    await tester.pumpAndSettle();
    expect(api.searchBodies.last.containsKey('requiredAmenities'), isFalse);
  });

  test('a saved search keeps its amenities', () {
    final filter = savedFilterFromJson({
      'requiredAmenities': [7, 3],
    })!;
    expect(filter.amenities, {3, 7});
    expect(filter.toJson(country: 'SG')['requiredAmenities'], [3, 7]);
  });
}
