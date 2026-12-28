import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shweeain_mobile/core/routing/app_routes.dart';
import 'package:shweeain_mobile/features/notifications/ui/inbox_page.dart';

import '../../helpers/fake_api.dart';
import '../../helpers/fake_auth.dart';
import '../../helpers/test_app.dart';

const _ad = '00000000-0000-7000-8000-0000000000a1';
const _request = '00000000-0000-7000-8000-0000000000b1';
const _ask = 'Ask for another review';

void main() {
  Future<void> open(WidgetTester tester, FakeApi api, String route) async {
    await pumpApp(
      tester,
      api: api,
      size: const Size(400, 1600),
      tokenStore: MemoryTokenStore(refreshToken: 'stored'),
    );
    GoRouter.of(tester.element(find.byType(Navigator).last)).push(route).ignore();
    await tester.pumpAndSettle();
  }

  FakeApi removedListing() {
    final api = FakeApi();
    api.post.ads.add(_ad, state: 'removed', title: 'Removed room');
    return api;
  }

  bool asked(FakeApi api) => api.requests.any((r) => r.url.path.startsWith('/appeals/'));

  testWidgets('the owner of a removed listing reads why and asks once', (tester) async {
    final api = removedListing()..appeals.removed(_ad);
    await open(tester, api, AppRoutes.myAd(_ad));
    expect(find.textContaining('Reason: suspected scam.'), findsOneWidget);
    expect(find.textContaining('You can ask once.'), findsOneWidget);

    await tester.tap(find.text(_ask));
    await tester.pumpAndSettle();
    final send = find.widgetWithText(FilledButton, 'Send');
    expect(tester.widget<FilledButton>(send).onPressed, isNull);
    await tester.enterText(find.byType(TextField), '   ');
    await tester.pump();
    expect(tester.widget<FilledButton>(send).onPressed, isNull);
    await tester.enterText(find.byType(TextField), 'x' * 1200);
    await tester.pump();
    expect(find.text('1000/1000'), findsOneWidget);
    await tester.enterText(find.byType(TextField), ' ဒါက ကျွန်တော့် အခန်းပါ။ ');
    await tester.pump();
    await tester.tap(send);
    await tester.pumpAndSettle();

    expect(api.appeals.sent, [('/appeals/v1/listings/$_ad', 'ဒါက ကျွန်တော့် အခန်းပါ။')]);
    expect(find.text('Sent. We will tell you the result in your notifications.'), findsOneWidget);
    expect(find.textContaining('You asked for another review on'), findsOneWidget);
    expect(find.text(_ask), findsNothing);
  });

  testWidgets('a refused request keeps the text and says why', (tester) async {
    final api = removedListing()
      ..appeals.removed(_ad)
      ..appeals.refuseNext = (409, 'appeal.window_closed');
    await open(tester, api, AppRoutes.myAd(_ad));
    await tester.tap(find.text(_ask));
    await tester.pumpAndSettle();
    await tester.enterText(find.byType(TextField), 'Please look again');
    await tester.pump();
    await tester.tap(find.widgetWithText(FilledButton, 'Send'));
    await tester.pumpAndSettle();
    expect(find.text('The time to ask for another review is over.'), findsOneWidget);
    expect(find.text('Please look again'), findsOneWidget);
    expect(api.appeals.sent, isEmpty);
  });

  for (final (status, text) in [
    ('declined', 'Someone else looked again. The ad stays removed. This decision is final.'),
    (null, 'The time to ask for another review is over.'),
    ('closed', 'Your request is closed.'),
  ]) {
    testWidgets('nothing more to ask when the answer is $status', (tester) async {
      await open(tester, removedListing()..appeals.removed(_ad, canAppeal: false, status: status), AppRoutes.myAd(_ad));
      expect(find.text(text), findsOneWidget);
      expect(find.text(_ask), findsNothing);
    });
  }

  testWidgets('without a record of the decision nothing is offered, and a live ad does not ask', (tester) async {
    final api = removedListing()..appeals.removed(_ad, known: false);
    await open(tester, api, AppRoutes.myAd(_ad));
    expect(asked(api), isTrue);
    expect(find.text(_ask), findsNothing);
    expect(find.textContaining('A moderator removed this ad'), findsNothing);

    final live = FakeApi();
    live.post.ads.add(_ad, title: 'Live room');
    await tester.pumpWidget(const SizedBox());
    await open(tester, live, AppRoutes.myAd(_ad));
    expect(asked(live), isFalse);
  });

  testWidgets('a room request a moderator removed says so and can be appealed; one the owner archived does not', (
    tester,
  ) async {
    final api = FakeApi()..appeals.removed(_request, reason: 'duplicate');
    api.wanted
      ..add(id: _request, mine: true, state: 'archived')
      ..ads[_request]!['removedAt'] = '2026-12-20T02:00:00Z';
    await open(tester, api, AppRoutes.myWantedAd(_request));
    expect(find.text('Removed'), findsOneWidget);
    expect(find.textContaining('Reason: duplicate ad.'), findsOneWidget);
    await tester.tap(find.text(_ask));
    await tester.pumpAndSettle();
    await tester.enterText(find.byType(TextField), 'It is not a duplicate');
    await tester.pump();
    await tester.tap(find.widgetWithText(FilledButton, 'Send'));
    await tester.pumpAndSettle();
    expect(api.appeals.sent.single, ('/appeals/v1/wanted/$_request', 'It is not a duplicate'));

    final own = FakeApi();
    own.wanted.add(id: _request, mine: true, state: 'archived');
    await tester.pumpWidget(const SizedBox());
    await open(tester, own, AppRoutes.myWantedAd(_request));
    expect(find.text('Archived'), findsOneWidget);
    expect(asked(own), isFalse);
  });

  testWidgets('the answers read in words; an unknown decision reads as removed', (tester) async {
    final api = FakeApi();
    for (final (kind, decision) in [
      ('listing', 'restored'),
      ('listing', 'photo_removed'),
      ('wanted_request', 'restored'),
      ('listing', 'appeal_declined'),
      ('wanted_request', 'appeal_declined'),
      ('listing', 'a_decision_from_the_future'),
    ]) {
      api.alerts.addInbox('moderation_notice', {'subjectKind': kind, 'decision': decision, 'reason': 'scam'});
    }

    await pumpApp(
      tester,
      api: api,
      size: const Size(400, 1600),
      tokenStore: MemoryTokenStore(refreshToken: 'stored'),
    );
    await tester.tap(find.byType(InboxBell));
    await tester.pumpAndSettle();
    expect(find.text('Your listing was given back'), findsOneWidget);
    expect(find.text('A photo was removed from your listing'), findsOneWidget);
    expect(find.text('Your room request was given back'), findsOneWidget);
    expect(find.text('Your listing stays removed'), findsOneWidget);
    expect(find.text('Your room request stays removed'), findsOneWidget);
    expect(find.text('Your listing was removed'), findsOneWidget);
    expect(find.textContaining('open it to show it again'), findsNWidgets(2));
  });
}
