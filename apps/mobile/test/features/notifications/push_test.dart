import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shweeain_mobile/core/routing/app_routes.dart';
import 'package:shweeain_mobile/features/messages/ui/thread_page.dart';
import 'package:shweeain_mobile/features/notifications/data/push_registrar.dart';
import 'package:shweeain_mobile/features/notifications/data/push_target.dart';
import 'package:shweeain_mobile/l10n/generated/app_localizations.dart';

import '../../helpers/fake_api.dart';
import '../../helpers/fake_auth.dart';
import '../../helpers/fake_push.dart';
import '../../helpers/test_app.dart';

/// Phone notifications (FR-NTF-01, K-122): who is registered, when the phone is asked, and what a tap opens.
void main() {
  const conversation = '00000000-0000-7000-8000-00000000000a';

  Future<FakeApi> open(
    WidgetTester tester,
    FakePushSource push, {
    bool signedIn = true,
    Locale locale = const Locale('en'),
    bool Function()? openSettings,
    bool Function()? openAppSettings,
  }) async {
    final api = FakeApi(listings: [syntheticItem(1)], details: {listingId(1): syntheticDetail(1)});
    await pumpApp(
      tester,
      api: api,
      locale: locale,
      size: const Size(400, 1600),
      tokenStore: MemoryTokenStore(refreshToken: signedIn ? 'stored' : null),
      overrides: [
        pushSourceProvider.overrideWithValue(push),
        openPhoneNotificationSettingsProvider.overrideWithValue(() async => openSettings?.call() ?? true),
        openPhoneAppSettingsProvider.overrideWithValue(() async => openAppSettings?.call() ?? true),
      ],
    );
    return api;
  }

  Future<void> tapAndSettle(WidgetTester tester, Finder finder) async {
    await tester.tap(finder);
    await tester.pumpAndSettle();
  }

  Future<void> comeBack(WidgetTester tester) async {
    for (final state in [
      AppLifecycleState.inactive,
      AppLifecycleState.hidden,
      AppLifecycleState.inactive,
      AppLifecycleState.resumed,
    ]) {
      tester.binding.handleAppLifecycleStateChanged(state);
    }

    await tester.pumpAndSettle();
  }

  testWidgets('signed out, nothing is asked and nothing is registered', (tester) async {
    final push = FakePushSource(current: PushAccess.denied, answer: PushAccess.allowed);
    final api = await open(tester, push, signedIn: false);
    expect((push.questions, push.registered), (0, 0));
    expect(push.forgotten, 1);
    expect(api.alerts.devices, isEmpty);
  });

  testWidgets('signed in and allowed, the phone is registered in the language of the app', (tester) async {
    final push = FakePushSource(current: PushAccess.denied, answer: PushAccess.allowed);
    final api = await open(tester, push, locale: const Locale('my'));
    expect(push.questions, 1);
    expect(api.alerts.devices, {
      'token-1': {'token': 'token-1', 'platform': 'android', 'language': 'my'},
    });

    push.replaceId('token-2');
    await tester.pumpAndSettle();
    expect(api.alerts.devices.keys, contains('token-2'));
  });

  testWidgets(
    'refused, nothing is registered; the settings say so, and allowing it later works without a new question',
    (tester) async {
      final push = FakePushSource(current: PushAccess.denied);
      var opened = 0;
      final api = await open(tester, push, openSettings: () => ++opened > 0);
      expect((push.questions, push.registered), (1, 0));
      expect(api.alerts.devices, isEmpty);

      await tapAndSettle(tester, find.text('Account').last);
      await tapAndSettle(tester, find.text('Notifications'));
      expect(find.textContaining('Your phone does not show notifications'), findsOneWidget);
      await tapAndSettle(tester, find.text('Open phone settings'));
      expect(opened, 1);

      push.current = PushAccess.allowed;
      await comeBack(tester);
      expect(push.questions, 1);
      expect(api.alerts.devices.keys, ['token-1']);
      expect(find.textContaining('Your phone does not show notifications'), findsNothing);
    },
  );

  for (final locale in const [Locale('en'), Locale('my')]) {
    testWidgets('when allowed, the settings explain phones that stop apps: ${locale.languageCode}', (tester) async {
      var opened = 0;
      await open(tester, FakePushSource(), locale: locale, openAppSettings: () => ++opened > 0);
      final l10n = lookupAppLocalizations(locale);
      await tapAndSettle(tester, find.text(l10n.accountTitle).last);
      await tapAndSettle(tester, find.text(l10n.notificationSettingsTitle));
      expect(find.text(l10n.notificationHelpTitle), findsOneWidget);
      expect(find.text(l10n.notificationBlocked), findsNothing);
      await tapAndSettle(tester, find.text(l10n.notificationBlockedButton));
      expect(opened, 1);
    });
  }

  testWidgets('signing out removes the phone from the server and ends the registration', (tester) async {
    final push = FakePushSource();
    final api = await open(tester, push);
    expect(api.alerts.devices, isNotEmpty);

    await tapAndSettle(tester, find.text('Account').last);
    await tapAndSettle(tester, find.text('Sign out'));
    await tapAndSettle(tester, find.text('Sign out').last);
    expect(api.alerts.devices, isEmpty);
    expect(push.forgotten, 1);
  });

  testWidgets('a tapped message push opens the conversation', (tester) async {
    final push = FakePushSource();
    final api = await open(tester, push);
    push.tap({'kind': 'message_received', 'notificationId': listingId(9), 'conversationId': conversation});
    await tester.pumpAndSettle();
    expect(find.byType(ThreadPage), findsOneWidget);
    // Messages are not in the inbox.
    expect(api.requests.where((r) => r.url.path.endsWith('/read') && r.url.path.contains('/inbox/')), isEmpty);
  });

  testWidgets('a tapped room push opens the room and marks the inbox item read', (tester) async {
    final push = FakePushSource();
    final api = await open(tester, push);
    api.alerts.addInbox('saved_search_match', {'listingId': listingId(1), 'savedSearchName': 'Near work'});
    push.tap({
      'kind': 'saved_search_match',
      'notificationId': api.alerts.inbox.single['id'],
      'listingId': listingId(1),
    });
    await tester.pumpAndSettle();
    expect(find.text('Synthetic room 1'), findsWidgets);
    expect(api.alerts.unread, 0);
  });

  test('each kind has its screen; unknown or malformed data opens the inbox, never a path from the push', () {
    final id = listingId(1);
    expect(pushTarget({'kind': 'message_received', 'conversationId': id}), AppRoutes.conversation(id));
    expect(pushTarget({'kind': 'message_received', 'conversationId': '../account'}), AppRoutes.messages);
    expect(pushTarget({'kind': 'saved_search_match', 'listingId': id}), AppRoutes.listing(id));
    expect(pushTarget({'kind': 'saved_search_digest'}), AppRoutes.inbox);
    expect(pushTarget({'kind': 'wanted_match', 'listingId': id}), AppRoutes.matchingRequests(id));
    expect(pushTarget({'kind': 'expiry_reminder', 'listingId': id}), AppRoutes.myAd(id));
    expect(pushTarget({'kind': 'expiry_reminder', 'listingId': 'x/../..'}), AppRoutes.inbox);
    expect(pushTarget({'kind': 'moderation_notice', 'listingId': id}), AppRoutes.inbox);
    expect(pushTarget({'kind': 'something_new'}), AppRoutes.inbox);
    expect(pushTarget(const {}), AppRoutes.inbox);
  });
}
