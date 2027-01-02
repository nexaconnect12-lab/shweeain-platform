import 'dart:convert';

import 'package:flutter/foundation.dart' show defaultTargetPlatform;
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shweeain_mobile/core/share/sharer.dart';

import '../../helpers/fake_api.dart';
import '../../helpers/fake_auth.dart';
import '../../helpers/test_app.dart';

const _active = '00000000-0000-7000-8000-0000000000a1';
const _expired = '00000000-0000-7000-8000-0000000000a2';

class _RecordingSharer implements Sharer {
  final List<String> texts = [];

  @override
  Future<void> shareText(String text, {String? subject, Rect? origin}) async => texts.add(text);
}

void main() {
  /// Opens My ads from the Post tab, signed in with a ready advertiser profile.
  Future<FakeApi> openMyAds(WidgetTester tester, FakeApi api, {Sharer? sharer}) async {
    api.profile
      ..advertiserType = 'owner'
      ..acceptedVersion = 1;
    await pumpApp(
      tester,
      api: api,
      size: const Size(400, 2000),
      tokenStore: MemoryTokenStore(refreshToken: 'stored'),
      overrides: [if (sharer != null) sharerProvider.overrideWithValue(sharer)],
    );
    await tester.tap(find.text('Post').last);
    await tester.pumpAndSettle();
    await tester.tap(find.widgetWithText(ListTile, 'My ads'));
    await tester.pumpAndSettle();
    return api;
  }

  Future<void> openAd(WidgetTester tester, String title) async {
    await tester.tap(find.text(title));
    await tester.pumpAndSettle();
  }

  List<String> posts(FakeApi api) => [
    for (final r in api.requests)
      if (r.method == 'POST' && r.url.path.startsWith('/listings/v1/my-listings/')) r.url.path.split('/').last,
  ];

  group('My ads', () {
    testWidgets('lists each ad with its state, expiry and views; empty shows a message', (tester) async {
      final api = FakeApi();
      api.post.ads
        ..add(_active, title: 'Live room', expiresSoon: true, views: 7)
        ..add(_expired, state: 'expired', title: 'Old room');
      await openMyAds(tester, api);

      expect(find.text('Live room'), findsOneWidget);
      expect(find.text('Live'), findsOneWidget);
      expect(find.textContaining('Repost to keep it visible.'), findsOneWidget);
      expect(find.text('7 views in 30 days'), findsOneWidget);
      expect(find.text('Ad number 100001'), findsWidgets);
      expect(find.text('Old room'), findsOneWidget);
      expect(find.text('Expired'), findsOneWidget);
      expect(find.text('This ad has expired. Repost it to show it again.'), findsOneWidget);
    });

    testWidgets('asked whether the room is still available, the advertiser answers with one tap', (tester) async {
      final api = FakeApi();
      api.post.ads.add(_active, title: 'Live room', answerBy: '2026-12-27T02:00:00Z');
      await openMyAds(tester, api);
      expect(find.text('Is the room still available?'), findsOneWidget);
      await openAd(tester, 'Live room');

      expect(find.textContaining('Please answer by Dec 27, 2026.'), findsOneWidget);
      // The answers are offered once, in the question.
      expect(find.text('Still available'), findsOneWidget);
      expect(find.text('Mark as rented'), findsNothing);
      await tester.tap(find.widgetWithText(FilledButton, 'Still available'));
      await tester.pumpAndSettle();
      expect(posts(api), ['confirm-availability']);
      expect(find.text('Is the room still available?'), findsNothing);
      expect(find.text('Mark as rented'), findsOneWidget);
    });

    testWidgets('"Rented" in the question marks the ad as rented', (tester) async {
      final api = FakeApi();
      api.post.ads.add(_active, title: 'Live room', answerBy: '2026-12-27T02:00:00Z');
      await openMyAds(tester, api);
      await openAd(tester, 'Live room');
      await tester.tap(find.widgetWithText(OutlinedButton, 'Rented'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Mark as rented'));
      await tester.pumpAndSettle();
      expect(posts(api), ['mark-rented']);
    });

    testWidgets('an ad paused without an answer says why and comes back with one tap', (tester) async {
      final api = FakeApi();
      api.post.ads.add(_active, state: 'paused', title: 'Quiet room', pausedWithoutAnswer: true);
      await openMyAds(tester, api);
      await openAd(tester, 'Quiet room');
      expect(find.textContaining('paused because you did not answer'), findsOneWidget);
      expect(find.text('Show again'), findsNothing);
      await tester.tap(find.widgetWithText(FilledButton, 'Still available'));
      await tester.pumpAndSettle();
      expect(posts(api), ['confirm-availability']);
      expect(find.text('Live'), findsOneWidget);
    });

    testWidgets('an empty list says where ads appear', (tester) async {
      await openMyAds(tester, FakeApi());
      expect(find.text('No ads yet'), findsOneWidget);
    });

    testWidgets('an expired ad is reposted in two taps with the confirmed rent and a move-in date not in the past', (
      tester,
    ) async {
      final api = FakeApi();
      api.post.ads.add(_expired, state: 'expired', title: 'Old room', availableFrom: '2020-01-01');
      await openMyAds(tester, api);

      await tester.tap(find.widgetWithText(FilledButton, 'Repost'));
      await tester.pumpAndSettle();
      expect(find.text('Repost ad'), findsOneWidget);
      await tester.tap(find.text('Repost now'));
      await tester.pumpAndSettle();

      expect(api.post.ads.reposts, hasLength(1));
      final body = api.post.ads.reposts.single;
      expect(body['priceAmount'], 850);
      expect(body['priceBasis'], 'per_room');
      final now = DateTime.now();
      final today = DateTime(now.year, now.month, now.day);
      expect(DateTime.parse(body['availableFrom']! as String).isBefore(today), isFalse);
      expect(find.text('Your ad is live again.'), findsOneWidget);
      expect(find.text('Live'), findsOneWidget);
    });

    testWidgets('a repost of an ad changed while hidden says it waits for review', (tester) async {
      final api = FakeApi();
      api.post.ads
        ..add(_expired, state: 'expired', title: 'Old room')
        ..holdReposts = true;
      await openMyAds(tester, api);

      await tester.tap(find.widgetWithText(FilledButton, 'Repost'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Repost now'));
      await tester.pumpAndSettle();
      expect(find.text('A moderator checks your changes before the ad shows again.'), findsOneWidget);
      expect(find.text('Waiting for review'), findsOneWidget);
    });

    testWidgets('opening a live ad sends the sign-in token, so the advertiser\'s own view is not counted', (
      tester,
    ) async {
      final api = FakeApi();
      api.post.ads.add(_active, title: 'Live room');
      await openMyAds(tester, api);
      await openAd(tester, 'Live room');

      await tester.tap(find.text('View ad'));
      await tester.pumpAndSettle();
      final detail = api.requests.lastWhere((r) => r.method == 'GET' && r.url.path == '/listings/v1/listings/$_active');
      expect(detail.headers['Authorization'] ?? detail.headers['authorization'], startsWith('Bearer '));
    });

    testWidgets('the repost dialog refuses an empty rent and nothing is sent', (tester) async {
      final api = FakeApi();
      api.post.ads.add(_expired, state: 'expired', title: 'Old room');
      await openMyAds(tester, api);

      await tester.tap(find.widgetWithText(FilledButton, 'Repost'));
      await tester.pumpAndSettle();
      await tester.enterText(find.widgetWithText(TextField, '850'), '');
      await tester.tap(find.text('Repost now'));
      await tester.pumpAndSettle();

      expect(find.text('Enter the monthly rent.'), findsOneWidget);
      expect(api.post.ads.reposts, isEmpty);
    });

    testWidgets('during the cooldown the ad says when it can be reposted', (tester) async {
      final api = FakeApi();
      api.post.ads.add(_active, title: 'Live room', repostOpen: false);
      await openMyAds(tester, api);
      expect(find.widgetWithText(FilledButton, 'Repost'), findsNothing);

      await openAd(tester, 'Live room');
      expect(find.textContaining('You can repost from'), findsOneWidget);
      final repost = tester.widget<FilledButton>(find.widgetWithText(FilledButton, 'Repost'));
      expect(repost.onPressed, isNull);
    });

    testWidgets('the manage screen shows only the allowed actions and pauses and resumes', (tester) async {
      final api = FakeApi();
      api.post.ads.add(_active, title: 'Live room');
      await openMyAds(tester, api);
      await openAd(tester, 'Live room');

      expect(find.text('Pause'), findsOneWidget);
      expect(find.text('Show again'), findsNothing);
      expect(find.text('Delete'), findsNothing);

      await tester.tap(find.text('Pause'));
      await tester.pumpAndSettle();
      expect(posts(api), ['pause']);
      expect(find.text('Paused'), findsOneWidget);
      expect(find.text('Show again'), findsOneWidget);

      await tester.tap(find.text('Show again'));
      await tester.pumpAndSettle();
      expect(posts(api), ['pause', 'resume']);
      expect(find.text('Live'), findsOneWidget);
    });

    testWidgets('marking as rented asks first; cancelling sends nothing', (tester) async {
      final api = FakeApi();
      api.post.ads.add(_active, title: 'Live room');
      await openMyAds(tester, api);
      await openAd(tester, 'Live room');

      await tester.tap(find.text('Mark as rented'));
      await tester.pumpAndSettle();
      expect(find.text('Mark as rented?'), findsOneWidget);
      await tester.tap(find.text('Cancel'));
      await tester.pumpAndSettle();
      expect(posts(api), isEmpty);

      await tester.tap(find.text('Mark as rented'));
      await tester.pumpAndSettle();
      await tester.tap(find.descendant(of: find.byType(AlertDialog), matching: find.text('Mark as rented')));
      await tester.pumpAndSettle();
      expect(posts(api), ['mark-rented']);
      expect(find.text('Rented'), findsOneWidget);
    });

    testWidgets('deleting asks first, then the ad leaves the list', (tester) async {
      final api = FakeApi();
      api.post.ads.add(_expired, state: 'expired', title: 'Old room');
      await openMyAds(tester, api);
      await openAd(tester, 'Old room');

      await tester.tap(find.text('Delete'));
      await tester.pumpAndSettle();
      expect(find.text('Delete this ad?'), findsOneWidget);
      await tester.tap(find.descendant(of: find.byType(AlertDialog), matching: find.text('Delete')));
      await tester.pumpAndSettle();

      expect(api.post.ads.listings, isEmpty);
      expect(find.text('No ads yet'), findsOneWidget);
    });

    testWidgets('views, shares and history are shown; sharing counts the share', (tester) async {
      final api = FakeApi();
      final sharer = _RecordingSharer();
      api.post.ads.add(_active, title: 'Live room');
      await openMyAds(tester, api, sharer: sharer);
      await openAd(tester, 'Live room');

      expect(find.text('12 views · 3 shares'), findsOneWidget);
      expect(find.text('Your own views are not counted.'), findsOneWidget);
      expect(find.textContaining('Edited · price, text'), findsOneWidget);
      expect(find.text('A moderator removed a photo'), findsOneWidget);
      expect(find.text('Published'), findsOneWidget);

      await tester.tap(find.text('Share'));
      await tester.pumpAndSettle();
      expect(sharer.texts.single, contains('Live room'));
      expect(sharer.texts.single, isNot(contains('990002')));
      expect(api.post.ads.shares[_active], 1);
    });

    testWidgets('the iPhone shows the share sign of Apple, Android its own', (tester) async {
      final api = FakeApi();
      api.post.ads.add(_active, title: 'Live room');
      await openMyAds(tester, api);
      await openAd(tester, 'Live room');
      final apple = defaultTargetPlatform == TargetPlatform.iOS;
      expect(
        find.widgetWithIcon(OutlinedButton, apple ? Icons.ios_share_outlined : Icons.share_outlined),
        findsOneWidget,
      );
    }, variant: TargetPlatformVariant.mobile());

    testWidgets('a rejected ad shows why and can be sent for review again', (tester) async {
      final api = FakeApi();
      api.post.ads.add(_active, state: 'rejected', title: 'Room', reviewReasons: ['link_in_text']);
      await openMyAds(tester, api);
      await openAd(tester, 'Room');

      expect(find.text('Why it waits for review'), findsOneWidget);
      expect(find.textContaining('A moderator did not approve this ad.'), findsOneWidget);
      await tester.tap(find.text('Send for review again'));
      await tester.pumpAndSettle();
      expect(posts(api), ['resubmit']);
      expect(find.text('Waiting for review'), findsOneWidget);
    });
  });

  group('Editing a published ad', () {
    Future<void> openEditor(WidgetTester tester, FakeApi api) async {
      await openMyAds(tester, api);
      await openAd(tester, 'Live room');
      await tester.tap(find.text('Edit'));
      await tester.pumpAndSettle();
    }

    Future<void> next(WidgetTester tester) async {
      await tester.tap(find.widgetWithText(FilledButton, 'Next'));
      await tester.pumpAndSettle();
    }

    Future<void> changeTitle(WidgetTester tester, String title) async {
      for (var i = 0; i < 4; i++) {
        await next(tester);
      }

      expect(find.text('Title and description'), findsWidgets);
      await tester.enterText(find.widgetWithText(TextField, 'Live room'), title);
      await tester.pump(const Duration(seconds: 2));
      await next(tester);
    }

    List<Map<String, Object?>> edits(FakeApi api) => [
      for (final r in api.requests)
        if (r.method == 'PUT' && r.url.path.startsWith('/listings/v1/my-listings/'))
          jsonDecode(r.body) as Map<String, Object?>,
    ];

    testWidgets('starts at the rent with the fixed parts explained, and saves only on Save', (tester) async {
      final api = FakeApi();
      api.post.ads.add(_active, title: 'Live room');
      await openEditor(tester, api);

      expect(find.text('Rent and costs'), findsWidgets);
      expect(find.textContaining('The address, the property and the rooms cannot change.'), findsOneWidget);
      // The arrangement and rooms are shown, not offered as choices.
      expect(find.textContaining('Room 1'), findsOneWidget);
      expect(find.widgetWithText(ChoiceChip, 'Shared room'), findsNothing);

      await changeTitle(tester, 'Bright room');
      expect(edits(api), isEmpty, reason: 'nothing is saved while typing');

      await tester.tap(find.text('Save changes'));
      await tester.pumpAndSettle();
      final sent = edits(api).single;
      expect(sent['version'], 1);
      expect(((sent['data']! as Map)['text']! as Map)['titleEn'], 'Bright room');
      expect(find.text('Changes saved.'), findsOneWidget);
      expect(find.text('Bright room'), findsOneWidget);
    });

    testWidgets('a change held for review says so with the reason', (tester) async {
      final api = FakeApi();
      api.post.ads
        ..add(_active, title: 'Live room')
        ..holdEdits = true;
      await openEditor(tester, api);
      await changeTitle(tester, 'Call 8123 4567');

      await tester.tap(find.text('Save changes'));
      await tester.pumpAndSettle();
      expect(find.text('Waiting for review'), findsWidgets);
      expect(find.textContaining('A moderator checks your changes'), findsOneWidget);
      await tester.tap(find.text('OK'));
      await tester.pumpAndSettle();
      expect(find.text('Waiting for review'), findsOneWidget);
    });

    testWidgets('a change made elsewhere is not overwritten: the user reloads', (tester) async {
      final api = FakeApi();
      api.post.ads
        ..add(_active, title: 'Live room')
        ..conflictNextEdit = true;
      await openEditor(tester, api);
      await changeTitle(tester, 'Bright room');

      await tester.tap(find.text('Save changes'));
      await tester.pumpAndSettle();
      expect(find.text('This ad was changed on another device. Load the latest version to continue.'), findsOneWidget);
      final save = tester.widget<FilledButton>(find.widgetWithText(FilledButton, 'Save changes'));
      expect(save.onPressed, isNull);
    });

    testWidgets('leaving with unsaved changes asks first', (tester) async {
      final api = FakeApi();
      api.post.ads.add(_active, title: 'Live room');
      await openEditor(tester, api);
      await tester.enterText(find.widgetWithText(TextField, '850'), '900');
      await tester.pump(const Duration(seconds: 2));

      await tester.tap(find.byType(BackButton));
      await tester.pumpAndSettle();
      expect(find.text('Discard your changes?'), findsOneWidget);
      await tester.tap(find.text('Discard'));
      await tester.pumpAndSettle();
      expect(edits(api), isEmpty);
      expect(find.text('Pause'), findsOneWidget);
    });
  });

  testWidgets('My ads and the manage screen at double text size in Myanmar do not overflow (NFR-ACC-01)', (
    tester,
  ) async {
    const my = Locale('my');
    final api = FakeApi();
    api.profile
      ..advertiserType = 'owner'
      ..acceptedVersion = 1;
    api.post.ads
      ..add(_active, title: 'Live room', expiresSoon: true, views: 3, answerBy: '2026-12-27T02:00:00Z')
      ..add(_expired, state: 'expired', title: 'Old room');
    await pumpApp(
      tester,
      api: api,
      locale: my,
      textScale: 2,
      size: const Size(400, 800),
      tokenStore: MemoryTokenStore(refreshToken: 'stored'),
    );
    final strings = await stringsFor(my);
    await tester.tap(find.text(strings.tabPost).last);
    await tester.pumpAndSettle();
    await tester.ensureVisible(find.widgetWithText(ListTile, strings.myAdsTitle));
    await tester.pumpAndSettle();
    await tester.tap(find.widgetWithText(ListTile, strings.myAdsTitle));
    await tester.pumpAndSettle();
    expect(tester.takeException(), isNull);
    expect(find.text(strings.adStateActive), findsOneWidget);

    await tester.tap(find.text('Live room'));
    await tester.pumpAndSettle();
    expect(tester.takeException(), isNull);
    await tester.drag(find.byType(ListView).last, const Offset(0, -3000));
    await tester.pumpAndSettle();
    expect(tester.takeException(), isNull);
  });
}
