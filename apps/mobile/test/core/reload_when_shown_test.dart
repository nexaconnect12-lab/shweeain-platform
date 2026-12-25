import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shweeain_mobile/core/routing/app_routes.dart';
import 'package:shweeain_mobile/features/notifications/state/notification_state.dart';

import '../helpers/fake_api.dart';
import '../helpers/fake_auth.dart';
import '../helpers/test_app.dart';

const _ad = '00000000-0000-7000-8000-0000000000a1';
const _request = '00000000-0000-7000-8000-0000000000b1';
const _requestPath = '/wanted/v1/my-requests/$_request';

/// Screens must not keep showing data that has changed on the server (K-192).
void main() {
  Future<void> open(WidgetTester tester, FakeApi api, {bool signedIn = true}) => pumpApp(
    tester,
    api: api,
    size: const Size(400, 1600),
    tokenStore: MemoryTokenStore(refreshToken: signedIn ? 'stored' : null),
  );

  Future<void> push(WidgetTester tester, String route) async {
    GoRouter.of(tester.element(find.byType(Navigator).last)).push(route).ignore();
    await tester.pumpAndSettle();
  }

  Future<void> tab(WidgetTester tester, String label) async {
    await tester.tap(find.descendant(of: find.byType(NavigationBar), matching: find.text(label)));
    await tester.pumpAndSettle();
  }

  Future<void> leave(WidgetTester tester) async {
    for (final state in [AppLifecycleState.inactive, AppLifecycleState.hidden, AppLifecycleState.paused]) {
      tester.binding.handleAppLifecycleStateChanged(state);
    }
    await tester.pump();
  }

  Future<void> comeBack(WidgetTester tester) async {
    for (final state in [AppLifecycleState.hidden, AppLifecycleState.inactive, AppLifecycleState.resumed]) {
      tester.binding.handleAppLifecycleStateChanged(state);
    }
    await tester.pumpAndSettle();
  }

  int calls(FakeApi api, String path) => api.requests.where((r) => r.method == 'GET' && r.url.path == path).length;

  group('the bell', () {
    const path = '/notifications/v1/inbox/unread-count';
    Finder bell(int unread) => find.byTooltip(unread == 0 ? 'Notifications' : 'Notifications, $unread unread');
    void notice(FakeApi api) => api.alerts.addInbox('expiry_reminder', {'listingId': _ad});

    testWidgets('asks once when the app opens, and again when its tab is shown', (tester) async {
      final api = FakeApi();
      await open(tester, api);
      expect(bell(0), findsOneWidget);
      expect(calls(api, path), 1);

      await tab(tester, 'Account');
      notice(api);
      await tab(tester, 'Search');
      expect(bell(1), findsOneWidget);
      expect(calls(api, path), 2);
    });

    testWidgets('asks again when a page above it closes and when the app comes back', (tester) async {
      final api = FakeApi();
      await open(tester, api);
      await push(tester, AppRoutes.wanted);
      notice(api);
      await tester.pageBack();
      await tester.pumpAndSettle();
      expect(bell(1), findsOneWidget);

      await leave(tester);
      notice(api);
      await comeBack(tester);
      expect(bell(2), findsOneWidget);
    });

    testWidgets('finds new items by itself, but only while it is visible', (tester) async {
      final api = FakeApi();
      await open(tester, api);
      notice(api);
      await tester.pump(inboxPollInterval);
      await tester.pumpAndSettle();
      expect(bell(1), findsOneWidget);

      await tab(tester, 'Account');
      final before = calls(api, path);
      await tester.pump(inboxPollInterval * 3);
      expect(calls(api, path), before);

      await tab(tester, 'Search');
      await leave(tester);
      final left = calls(api, path);
      await tester.pump(inboxPollInterval * 3);
      expect(calls(api, path), left);
      await comeBack(tester);
    });

    testWidgets('keeps its number without a connection, and asks nothing when signed out', (tester) async {
      final api = FakeApi();
      notice(api);
      await open(tester, api);
      api.offline = true;
      await tester.pump(inboxPollInterval);
      await tester.pumpAndSettle();
      expect(bell(1), findsOneWidget);

      await tester.pumpWidget(const SizedBox());
      final other = FakeApi();
      await open(tester, other, signedIn: false);
      await tester.pump(inboxPollInterval * 2);
      expect(calls(other, path), 0);
    });
  });

  group("the owner's pages", () {
    FakeApi withRequest() => FakeApi()..wanted.add(id: _request, mine: true);

    testWidgets('a request removed meanwhile is not live when opened again from another tab', (tester) async {
      final api = withRequest();
      await open(tester, api);
      await tab(tester, 'Post');
      await push(tester, AppRoutes.myWantedAd(_request));
      expect(find.text('Live'), findsOneWidget);

      // The page stays open in the Post tab.
      await tab(tester, 'Search');
      api.wanted.ads[_request]!['state'] = 'paused';
      await push(tester, AppRoutes.myWantedAd(_request));
      expect(find.text('Paused'), findsOneWidget);
      expect(find.text('Live'), findsNothing);
    });

    testWidgets('a request and its list load again when their tab is shown', (tester) async {
      final api = withRequest();
      await open(tester, api);
      await tab(tester, 'Post');
      await push(tester, AppRoutes.myWanted);
      await tab(tester, 'Search');
      api.wanted.ads[_request]!['state'] = 'paused';
      await tab(tester, 'Post');
      expect(find.text('Paused'), findsOneWidget);

      await push(tester, AppRoutes.myWantedAd(_request));
      await tab(tester, 'Search');
      api.wanted.ads[_request]!['state'] = 'active';
      await tab(tester, 'Post');
      expect(find.text('Live'), findsOneWidget);
      expect(find.text('Paused'), findsNothing);
    });

    testWidgets('an ad loads again when the app comes back', (tester) async {
      final api = FakeApi();
      api.post.ads.add(_ad, title: 'Room');
      await open(tester, api);
      await push(tester, AppRoutes.myAd(_ad));
      expect(find.text('Pause'), findsOneWidget);
      await leave(tester);
      api.post.ads.add(_ad, state: 'paused', title: 'Room');
      await comeBack(tester);
      expect(find.text('Pause'), findsNothing);
    });

    testWidgets('a failed reload keeps the page; one the person asked for says so', (tester) async {
      final api = withRequest();
      await open(tester, api);
      await push(tester, AppRoutes.myWantedAd(_request));
      api.offlinePaths.add(_requestPath);
      final before = calls(api, _requestPath);
      await leave(tester);
      await comeBack(tester);
      expect(calls(api, _requestPath), greaterThan(before));
      expect(find.text('Live'), findsOneWidget);
      expect(find.byType(SnackBar), findsNothing);

      await tester.fling(find.text('Live'), const Offset(0, 500), 1500);
      await tester.pump(const Duration(seconds: 1));
      await tester.pump(const Duration(minutes: 2));
      await tester.pump(const Duration(milliseconds: 500));
      expect(find.byType(SnackBar), findsOneWidget);
      expect(find.text('Live'), findsOneWidget);
    });

    testWidgets('a request that no longer exists does not stay on the screen', (tester) async {
      final api = withRequest();
      await open(tester, api);
      await push(tester, AppRoutes.myWantedAd(_request));
      await leave(tester);
      api.wanted.ads.remove(_request);
      await comeBack(tester);
      expect(find.text('Live'), findsNothing);
    });
  });
}
