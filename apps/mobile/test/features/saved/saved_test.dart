import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

import 'package:shweeain_mobile/features/search/ui/listing_detail_page.dart';

import '../../helpers/fake_api.dart';
import '../../helpers/fake_auth.dart';
import '../../helpers/test_app.dart';

/// Saved rooms, saved searches and the inbox (FR-TEN-01, FR-SRCH-17, FR-NTF-01; Phase 16).
void main() {
  FakeApi api0() => FakeApi(listings: [syntheticItem(1)], details: {listingId(1): syntheticDetail(1)});

  Future<FakeApi> open(WidgetTester tester, {bool signedIn = true, FakeApi? api}) async {
    final fake = api ?? api0();
    await pumpApp(
      tester,
      api: fake,
      size: const Size(400, 1600),
      tokenStore: MemoryTokenStore(refreshToken: signedIn ? 'stored' : null),
    );
    return fake;
  }

  Future<void> tapAndSettle(WidgetTester tester, Finder finder) async {
    await tester.tap(finder);
    await tester.pumpAndSettle();
  }

  group('saved rooms', () {
    testWidgets('signed out, the heart explains that saving needs an account and sends nothing', (tester) async {
      final api = await open(tester, signedIn: false);
      await tapAndSettle(tester, find.byType(Card).first);
      await tapAndSettle(tester, find.byTooltip('Save room'));

      expect(find.textContaining('Sign in to save rooms and searches'), findsOneWidget);
      expect(api.requests.where((r) => r.url.path.startsWith('/search/v1/saved-')), isEmpty);
    });

    testWidgets('the heart saves and removes, and the Saved tab lists rooms, unavailable ones too', (tester) async {
      final api = await open(tester);
      api.alerts.cards[listingId(1)] = syntheticItem(1);
      await tapAndSettle(tester, find.byType(Card).first);
      await tapAndSettle(tester, find.byTooltip('Save room'));
      expect(api.alerts.savedIds, [listingId(1)]);
      expect(find.byTooltip('Remove from saved'), findsOneWidget);

      api.alerts.savedIds.add(listingId(2));
      api.alerts.unavailable.add(listingId(2));
      await tapAndSettle(tester, find.text('Saved').last);
      expect(find.text('Synthetic room 1'), findsOneWidget);
      expect(find.text('No longer available'), findsOneWidget);

      await tapAndSettle(tester, find.byTooltip('Remove'));
      expect(api.alerts.savedIds, [listingId(1)]);
      expect(api.requests.any((r) => r.method == 'DELETE' && r.url.path.endsWith(listingId(2))), isTrue);
      expect(find.text('No longer available'), findsNothing);
    });

    testWidgets('the heart on a result card saves without opening the room', (tester) async {
      final api = await open(tester);
      await tapAndSettle(tester, find.byTooltip('Save room').first);
      expect(api.alerts.savedIds, hasLength(1));
      expect(find.byTooltip('Remove from saved'), findsOneWidget);
      expect(find.byType(ListingDetailPage), findsNothing);

      await tapAndSettle(tester, find.byTooltip('Remove from saved'));
      expect(api.alerts.savedIds, isEmpty);
    });

    testWidgets('signed out, the Saved tab asks to sign in', (tester) async {
      await open(tester, signedIn: false);
      await tapAndSettle(tester, find.text('Saved').last);
      expect(find.text('Sign in to TohEain'), findsOneWidget);
    });
  });

  group('saved searches', () {
    testWidgets('saving a search sends the filter without a sort, with a name and how often to alert', (tester) async {
      final api = await open(tester);
      await tapAndSettle(tester, find.byTooltip('Save search'));
      expect(find.widgetWithText(FilledButton, 'Save'), findsOneWidget);
      // No name, no save.
      expect(tester.widget<FilledButton>(find.widgetWithText(FilledButton, 'Save')).onPressed, isNull);

      await tester.enterText(find.byType(TextField), '  Near work ');
      await tester.pump();
      await tapAndSettle(tester, find.text('Once a day'));
      await tapAndSettle(tester, find.widgetWithText(FilledButton, 'Save'));

      final sent = api.alerts.sentSearches.single;
      expect(sent['name'], 'Near work');
      expect(sent['frequency'], 'daily');
      expect((sent['filter']! as Map).containsKey('sort'), isFalse);
      expect((sent['filter']! as Map)['country'], 'SG');
      expect(find.textContaining('Search saved.'), findsOneWidget);

      await tapAndSettle(tester, find.text('Saved').last);
      await tapAndSettle(tester, find.text('Searches'));
      expect(find.text('Near work'), findsOneWidget);
      expect(find.text('Alerts: Once a day'), findsOneWidget);
    });

    testWidgets('alerts can be turned off and a search removed; the limit is explained', (tester) async {
      final api = api0();
      api.alerts.searches.add({
        'id': '00000000-0000-7000-a000-0000000000ff',
        'name': 'Cheap rooms',
        'filter': {
          'filterVersion': 1,
          'country': 'SG',
          'price': {'basis': 'per_room', 'min': null, 'max': 900.0},
          'roomTypes': ['common'],
        },
        'frequency': 'instant',
        'alertsEnabled': true,
      });
      api.alerts.maxSearches = 1;
      await open(tester, api: api);

      await tapAndSettle(tester, find.byTooltip('Save search'));
      await tester.enterText(find.byType(TextField), 'One more');
      await tester.pump();
      await tapAndSettle(tester, find.widgetWithText(FilledButton, 'Save'));
      expect(find.text('You have saved the most searches allowed. Remove one first.'), findsOneWidget);

      await tapAndSettle(tester, find.text('Saved').last);
      await tapAndSettle(tester, find.text('Searches'));
      expect(find.text('Alerts: Right away'), findsOneWidget);
      await tapAndSettle(tester, find.byTooltip('Search options'));
      await tapAndSettle(tester, find.text('Turn alerts off'));
      expect(find.text('Alerts off'), findsOneWidget);
      expect(api.alerts.searches.single['alertsEnabled'], isFalse);

      await tapAndSettle(tester, find.byTooltip('Search options'));
      await tapAndSettle(tester, find.text('Remove').last);
      await tapAndSettle(tester, find.widgetWithText(TextButton, 'Remove'));
      expect(api.alerts.searches, isEmpty);
      expect(find.text('No saved searches yet'), findsOneWidget);
    });

    testWidgets('signing out and in again never shows the previous account\'s searches', (tester) async {
      final api = api0();
      api.alerts.searches.add({
        'id': '00000000-0000-7000-a000-0000000000fd',
        'name': 'First person',
        'filter': {'filterVersion': 1, 'country': 'SG'},
        'frequency': 'instant',
        'alertsEnabled': true,
      });
      await open(tester, api: api);
      await tapAndSettle(tester, find.text('Saved').last);
      await tapAndSettle(tester, find.text('Searches'));
      expect(find.text('First person'), findsOneWidget);

      await tapAndSettle(tester, find.text('Account').last);
      await tapAndSettle(tester, find.text('Sign out'));
      await tapAndSettle(tester, find.widgetWithText(TextButton, 'Sign out'));
      api.alerts.searches
        ..clear()
        ..add({
          'id': '00000000-0000-7000-a000-0000000000fc',
          'name': 'Second person',
          'filter': {'filterVersion': 1, 'country': 'SG'},
          'frequency': 'daily',
          'alertsEnabled': true,
        });
      await tapAndSettle(tester, find.widgetWithText(FilledButton, 'Sign in'));

      await tapAndSettle(tester, find.text('Saved').last);
      await tapAndSettle(tester, find.text('Searches'));
      expect(find.text('First person'), findsNothing);
      expect(find.text('Second person'), findsOneWidget);
    });

    testWidgets('opening a saved search shows its results with its filter', (tester) async {
      final api = api0();
      api.alerts.searches.add({
        'id': '00000000-0000-7000-a000-0000000000fe',
        'name': 'Common rooms',
        'filter': {
          'filterVersion': 1,
          'country': 'SG',
          'price': {'basis': 'per_room', 'min': null, 'max': '900.00'},
          'roomTypes': ['common'],
        },
        'frequency': 'instant',
        'alertsEnabled': true,
      });
      await open(tester, api: api);
      await tapAndSettle(tester, find.text('Saved').last);
      await tapAndSettle(tester, find.text('Searches'));
      await tapAndSettle(tester, find.text('Common rooms'));

      final body = api.searchBodies.last;
      expect(body['roomTypes'], ['common']);
      expect((body['price']! as Map)['max'], 900);
    });
  });

  group('inbox', () {
    testWidgets('the bell counts unread items; opening one marks it read and items read in the reader language', (
      tester,
    ) async {
      final api = api0();
      api.alerts
        ..addInbox('expiry_reminder', {'listingId': listingId(3), 'expiresAt': '2026-12-20T00:00:00Z'}, read: true)
        ..addInbox('wanted_match', {'requestId': listingId(4), 'listingId': listingId(3)})
        ..addInbox('saved_search_match', {
          'savedSearchId': listingId(5),
          'savedSearchName': 'Near work',
          'listingId': listingId(1),
          'titleEn': 'Synthetic room 1',
          'titleMy': null,
        })
        ..addInbox('expiry_reminder', {'listingId': listingId(3), 'step': 'ask'}, read: true)
        ..addInbox('expiry_reminder', {'listingId': listingId(3), 'step': 'paused'}, read: true)
        ..addInbox('some_future_kind', {});
      await open(tester, api: api);

      expect(find.byTooltip('Notifications, 3 unread'), findsOneWidget);
      await tapAndSettle(tester, find.byTooltip('Notifications, 3 unread'));
      expect(find.text('New room for "Near work"'), findsOneWidget);
      expect(find.text('Someone is looking for a room like yours'), findsOneWidget);
      expect(find.text('Your ad expires soon'), findsOneWidget);
      expect(find.text('Is the room still available?'), findsOneWidget);
      expect(find.text('Your ad is paused'), findsOneWidget);

      await tapAndSettle(tester, find.text('New room for "Near work"'));
      expect(api.requests.any((r) => r.method == 'POST' && r.url.path.endsWith('/read')), isTrue);
      // It opens the room.
      expect(find.text('Synthetic room 1'), findsWidgets);
      await tester.pageBack();
      await tester.pumpAndSettle();

      await tapAndSettle(tester, find.byTooltip('Mark all as read'));
      expect(api.alerts.unread, 0);
      expect(find.byTooltip('Mark all as read'), findsNothing);
    });

    testWidgets('notification settings change which pushes come; the kinds wait for the main switch', (tester) async {
      final api = await open(tester);
      await tapAndSettle(tester, find.text('Account').last);
      await tapAndSettle(tester, find.text('Notifications'));
      expect(find.text('None between 22:00 and 08:00 Singapore time.'), findsOneWidget);

      await tapAndSettle(tester, find.text('People looking for a room like yours'));
      expect(api.alerts.preferences['wantedAlerts'], isFalse);

      SwitchListTile text() => tester.widget(find.widgetWithText(SwitchListTile, 'Show message text'));
      await tapAndSettle(tester, find.text('Show message text'));
      expect(api.alerts.preferences['messageText'], isFalse);
      expect(text().onChanged, isNotNull);
      await tapAndSettle(tester, find.text('New messages'));
      expect(api.alerts.preferences['messages'], isFalse);
      expect(text().onChanged, isNull);

      await tapAndSettle(tester, find.text('Phone notifications'));
      expect(api.alerts.preferences['pushEnabled'], isFalse);
      final kind = tester.widget<SwitchListTile>(find.widgetWithText(SwitchListTile, 'Reminders about my ads'));
      expect(kind.onChanged, isNull);
    });

    testWidgets('signed out, the inbox asks to sign in and the bell asks nothing', (tester) async {
      final api = await open(tester, signedIn: false);
      expect(api.requests.where((r) => r.url.path.startsWith('/notifications/')), isEmpty);
      await tapAndSettle(tester, find.byTooltip('Notifications'));
      expect(find.text('Sign in to see alerts about new rooms and your ads.'), findsOneWidget);
    });
  });
}
