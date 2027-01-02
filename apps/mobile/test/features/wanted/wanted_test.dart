import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shweeain_mobile/core/routing/app_routes.dart';

import '../../helpers/fake_api.dart';
import '../../helpers/fake_auth.dart';
import '../../helpers/test_app.dart';

const _listing = '00000000-0000-7000-8000-0000000000a1';

void main() {
  Future<void> signedIn(WidgetTester tester, FakeApi api, {bool advertiser = false}) async {
    if (advertiser) {
      api.profile
        ..advertiserType = 'owner'
        ..acceptedVersion = 1;
    }
    await pumpApp(
      tester,
      start: AppRoutes.search,
      api: api,
      size: const Size(400, 2400),
      tokenStore: MemoryTokenStore(refreshToken: 'stored'),
    );
  }

  Future<void> openMyRequests(WidgetTester tester) async {
    await tester.tap(find.text('Post').last);
    await tester.pumpAndSettle();
    await tester.tap(find.widgetWithText(ListTile, 'My room requests'));
    await tester.pumpAndSettle();
  }

  Future<void> tapVisible(WidgetTester tester, Finder finder) async {
    await tester.ensureVisible(finder);
    await tester.pumpAndSettle();
    await tester.tap(finder);
    await tester.pumpAndSettle();
  }

  List<String> calls(FakeApi api) => [
    for (final r in api.requests)
      if (r.url.path.startsWith('/wanted/v1/')) '${r.method} ${r.url.path.replaceFirst('/wanted/v1/', '')}',
  ];

  group('Room requests', () {
    testWidgets('browsing needs sign-in and asks nothing of the server until then', (tester) async {
      final api = FakeApi();
      api.wanted.add();
      await pumpApp(tester, api: api, start: AppRoutes.search);
      await tester.tap(find.byTooltip('Room requests'));
      await tester.pumpAndSettle();

      expect(find.text('Sign in to TohEain'), findsOneWidget);
      expect(calls(api).where((c) => c.startsWith('GET requests')), isEmpty);
    });

    testWidgets('signed-in users browse, filter by kind and open a request without seeing who posted it', (
      tester,
    ) async {
      final api = FakeApi();
      api.wanted
        ..add(budget: 950)
        ..add(kind: 'group_seeking', description: 'Two friends looking together.');
      await signedIn(tester, api);
      await tester.tap(find.byTooltip('Room requests'));
      await tester.pumpAndSettle();

      expect(find.text('Up to S\$950 per person'), findsOneWidget);
      expect(find.text('Two friends looking together.'), findsOneWidget);

      await tester.tap(find.widgetWithText(FilterChip, 'A place for our group'));
      await tester.pumpAndSettle();
      expect(api.requests.last.url.queryParameters['kind'], 'group_seeking');
      expect(find.text('Up to S\$950 per person'), findsNothing);

      await tester.tap(find.text('Two friends looking together.'));
      await tester.pumpAndSettle();
      expect(find.text('2 people'), findsOneWidget);
      expect(find.text('Test Central'), findsOneWidget);
      expect(find.text('Works night shifts'), findsOneWidget);
      expect(find.textContaining('Your name and contact details are never shown'), findsOneWidget);
    });

    testWidgets('Find rooms like this runs the request as a search', (tester) async {
      final api = FakeApi();
      api.wanted.add(budget: 900);
      await signedIn(tester, api);
      await tester.tap(find.byTooltip('Room requests'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Up to S\$900 per person'));
      await tester.pumpAndSettle();

      await tester.tap(find.text('Find rooms like this'));
      await tester.pumpAndSettle();
      final body = api.searchBodies.last;
      expect(body['price'], {'basis': 'per_person', 'max': 900});
      expect((body['location']! as Map)['stations'], [1]);
      expect((body['location']! as Map)['maxDistanceM'], 800);
      expect(body['roomTypes'], ['common']);
      expect(body['availability'], {'moveIn': '2027-02-08'});
    });

    testWidgets('anyone signed in can post a request; no advertiser profile is needed', (tester) async {
      final api = FakeApi();
      await signedIn(tester, api);
      await tester.tap(find.text('Post').last);
      await tester.pumpAndSettle();
      await tester.tap(find.text('Looking for a room? Post a request'));
      await tester.pumpAndSettle();
      expect(find.text('Tell people what you need'), findsOneWidget);

      await tester.tap(find.text('New request'));
      await tester.pumpAndSettle();
      await tapVisible(tester, find.byKey(const Key('wantedSubmit')));
      expect(find.text('Enter the most you can pay, for example 900.'), findsOneWidget);
      expect(calls(api).where((c) => c == 'POST my-requests'), isEmpty);

      await tester.enterText(find.byKey(const Key('wantedBudget')), '880');
      await tester.enterText(find.byKey(const Key('wantedDescriptionEn')), 'Quiet student, non-smoker.');
      await tapVisible(tester, find.widgetWithText(FilterChip, 'Quiet home').last);
      expect(find.text('Chat in the app: always on'), findsOneWidget);
      expect(find.widgetWithText(FilterChip, 'Chat in the app'), findsNothing);
      await tapVisible(tester, find.widgetWithText(FilterChip, 'Viber'));
      await tapVisible(tester, find.byKey(const Key('wantedSubmit')));

      final sent = api.wanted.sent.single;
      expect(sent['kind'], 'room_wanted');
      expect((sent['criteria']! as Map)['budget'], {'max': 880, 'basis': 'per_person'});
      expect((sent['lifestyle']! as Map)['lookingFor'], ['quiet_home']);
      expect(sent['description'], {'en': 'Quiet student, non-smoker.'});
      expect(sent['contactChannels'], ['in_app_chat', 'viber']);
      expect(jsonEncode(sent), isNot(contains('null')));
      expect(find.text('Your request is live.'), findsOneWidget);
      expect(find.text('Live'), findsOneWidget);
    });

    testWidgets('a request with a phone number waits for a moderator', (tester) async {
      final api = FakeApi();
      await signedIn(tester, api);
      await openMyRequests(tester);
      await tester.tap(find.text('New request'));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('wantedBudget')), '900');
      await tester.enterText(find.byKey(const Key('wantedDescriptionEn')), 'Call me at 9123 4567');
      await tapVisible(tester, find.byKey(const Key('wantedSubmit')));

      expect(find.text('Saved. A moderator checks your request before it is shown.'), findsOneWidget);
      expect(find.text('Waiting for review'), findsWidgets);
    });

    testWidgets('the owner pauses, marks found and deletes a request with the commands the server allows', (
      tester,
    ) async {
      final api = FakeApi();
      api.wanted.add(mine: true, description: 'My own request');
      await signedIn(tester, api);
      await openMyRequests(tester);
      await tester.tap(find.text('My own request'));
      await tester.pumpAndSettle();

      expect(find.text('Delete'), findsNothing);
      await tester.tap(find.text('Pause'));
      await tester.pumpAndSettle();
      expect(find.text('Paused'), findsOneWidget);
      await tester.tap(find.text('I found a place'));
      await tester.pumpAndSettle();
      expect(find.text('Found'), findsOneWidget);

      await tester.tap(find.text('Delete'));
      await tester.pumpAndSettle();
      await tester.tap(find.widgetWithText(TextButton, 'Delete').last);
      await tester.pumpAndSettle();
      expect(
        calls(api),
        containsAllInOrder([
          'POST my-requests/${api.wanted.ads.keys.single}/pause',
          'POST my-requests/${api.wanted.ads.keys.single}/mark-found',
          'DELETE my-requests/${api.wanted.ads.keys.single}',
        ]),
      );
      expect(find.text('Tell people what you need'), findsOneWidget);
    });

    testWidgets('an empty first page with more to come offers more instead of saying there are none', (tester) async {
      final api = FakeApi();
      api.wanted
        ..pageSize = 2
        ..emptyFirstPage = true
        ..add(description: 'First request')
        ..add(description: 'Second request')
        ..add(description: 'Third request');
      await signedIn(tester, api);
      await tester.tap(find.byTooltip('Room requests'));
      await tester.pumpAndSettle();

      expect(find.text('No requests yet'), findsNothing);
      await tapVisible(tester, find.text('Show more requests'));
      expect(find.text('First request'), findsOneWidget);
      expect(find.text('Second request'), findsOneWidget);
      await tapVisible(tester, find.text('Show more requests'));
      expect(find.text('Third request'), findsOneWidget);
      expect(find.text('Show more requests'), findsNothing);
    });

    testWidgets('the owner edits a request with its version; retired lifestyle items keep their name', (tester) async {
      final api = FakeApi();
      final id = api.wanted.add(mine: true, description: 'Before the change');
      ((api.wanted.ads[id]!['ad']! as Map)['lifestyle']! as Map)['aboutMe'] = ['student'];
      await signedIn(tester, api);
      await openMyRequests(tester);
      await tester.tap(find.text('Before the change'));
      await tester.pumpAndSettle();
      expect(find.text('Student'), findsOneWidget);

      await tester.tap(find.text('Edit'));
      await tester.pumpAndSettle();
      expect(find.text('A room for me'), findsOneWidget);
      expect(find.widgetWithText(FilterChip, 'Student'), findsOneWidget);
      await tester.enterText(find.byKey(const Key('wantedDescriptionEn')), 'After the change');
      await tapVisible(tester, find.byKey(const Key('wantedSubmit')));

      final put = api.requests.lastWhere((r) => r.method == 'PUT');
      final body = jsonDecode(put.body) as Map<String, Object?>;
      expect(body['version'], 1);
      expect(body['kind'], 'room_wanted');
      expect((body['lifestyle']! as Map)['aboutMe'], ['student']);
      expect(find.text('Your request is live.'), findsOneWidget);
      expect(find.text('After the change'), findsOneWidget);
    });

    testWidgets('amenities a person would like are sent, shown by name and never narrow the search', (tester) async {
      final api = FakeApi();
      final id = api.wanted.add(mine: true, description: 'With wishes', amenities: [9]);
      await signedIn(tester, api);
      await openMyRequests(tester);
      await tester.tap(find.text('With wishes'));
      await tester.pumpAndSettle();
      expect(find.text('Amenities I would like'), findsOneWidget);
      expect(find.text('Old heater'), findsOneWidget);
      expect(find.textContaining('Ask the advertiser'), findsNothing);

      await tester.tap(find.text('Edit'));
      await tester.pumpAndSettle();
      expect(find.text('Owners see these. Rooms that do not state them are still found for you.'), findsOneWidget);
      await tapVisible(tester, find.widgetWithText(FilterChip, 'Old heater (no longer offered)'));
      await tapVisible(tester, find.widgetWithText(FilterChip, 'Wi-Fi'));
      await tapVisible(tester, find.widgetWithText(FilterChip, 'Air conditioning'));
      await tapVisible(tester, find.byKey(const Key('wantedSubmit')));
      final body = jsonDecode(api.requests.lastWhere((r) => r.method == 'PUT').body) as Map<String, Object?>;
      expect((body['criteria']! as Map)['preferredAmenityIds'], [3, 6]);

      GoRouter.of(tester.element(find.byType(Scaffold).first)).go(AppRoutes.wantedAd(id));
      await tester.pumpAndSettle();
      await tapVisible(tester, find.text('Find rooms like this'));
      expect(jsonEncode(api.searchBodies.last), isNot(contains('menit')));
    });

    testWidgets('areas are chosen within the limit, shown by name and used by Find rooms', (tester) async {
      final api = FakeApi();
      final id = api.wanted.add(
        mine: true,
        description: 'With areas',
        areas: [
          {
            'id': 4,
            'name': {'en': 'Harbour Town', 'my': null},
          },
        ],
      );
      await signedIn(tester, api);
      await openMyRequests(tester);
      await tester.tap(find.text('With areas'));
      await tester.pumpAndSettle();
      expect(find.text('Harbour Town'), findsWidgets);

      await tester.tap(find.text('Edit'));
      await tester.pumpAndSettle();
      await tapVisible(tester, find.text('Choose areas'));
      expect(tester.widget<CheckboxListTile>(find.widgetWithText(CheckboxListTile, 'Harbour Town')).value, isTrue);
      await tester.tap(find.text('Synthetic West'));
      await tester.pump();
      await tester.tap(find.text('Done'));
      await tester.pumpAndSettle();
      expect(find.text('Harbour Town, Synthetic West'), findsOneWidget);
      await tapVisible(tester, find.byKey(const Key('wantedSubmit')));
      final body = jsonDecode(api.requests.lastWhere((r) => r.method == 'PUT').body) as Map<String, Object?>;
      expect((body['criteria']! as Map)['areaIds'], [2, 4]);

      // Found again from the answer of the server, which this fake leaves as it was.
      GoRouter.of(tester.element(find.byType(Scaffold).first)).go(AppRoutes.wantedAd(id));
      await tester.pumpAndSettle();
      await tapVisible(tester, find.text('Find rooms like this'));
      expect((api.searchBodies.last['location']! as Map)['areas'], isNotEmpty);
    });

    testWidgets('a retired lifestyle item is not offered on a new request', (tester) async {
      await signedIn(tester, FakeApi());
      await openMyRequests(tester);
      await tester.tap(find.text('New request'));
      await tester.pumpAndSettle();
      expect(find.widgetWithText(FilterChip, 'Quiet home'), findsNWidgets(2));
      expect(find.widgetWithText(FilterChip, 'Student'), findsNothing);
    });

    testWidgets('a deep link to a listing that is not a UUID shows not found', (tester) async {
      final api = FakeApi();
      await pumpApp(tester, api: api, start: AppRoutes.search);
      final context = tester.element(find.byType(Scaffold).first);
      GoRouter.of(context).go('/search/listing/not-a-uuid');
      await tester.pumpAndSettle();
      expect(api.requests.where((r) => r.url.path.contains('not-a-uuid')), isEmpty);
    });

    testWidgets('an advertiser sees the requests their live listing fits', (tester) async {
      final api = FakeApi();
      api.post.ads.add(_listing, title: 'Live room');
      final fit = api.wanted.add(budget: 1000, description: 'Nurse near Test Central');
      api.wanted.matches[_listing] = [fit];
      await signedIn(tester, api, advertiser: true);
      await tester.tap(find.text('Post').last);
      await tester.pumpAndSettle();
      await tester.tap(find.widgetWithText(ListTile, 'My ads'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Live room'));
      await tester.pumpAndSettle();

      await tester.tap(find.text('Requests that fit'));
      await tester.pumpAndSettle();
      expect(find.text('1 person is looking for a room like yours.'), findsOneWidget);
      expect(find.text('Nurse near Test Central'), findsOneWidget);
      // Search finds the requests; Core returns them (Phase 16).
      expect(api.requests.any((r) => r.url.path == '/search/v1/listings/$_listing/wanted-matches'), isTrue);
      expect(api.requests.last.url.path, '/wanted/v1/requests/batch');
    });
  });
}
