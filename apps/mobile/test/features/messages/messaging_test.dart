import 'dart:async';

import 'package:flutter/foundation.dart' show defaultTargetPlatform;
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_riverpod/misc.dart' show Override;
import 'package:shweeain_mobile/l10n/generated/app_localizations.dart';
import 'package:shweeain_mobile/core/api/api_client.dart';
import 'package:shweeain_mobile/core/auth/auth_controller.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shweeain_mobile/core/routing/app_routes.dart';
import 'package:shweeain_mobile/core/share/share_links.dart';
import 'package:shweeain_mobile/core/share/sharer.dart';
import 'package:shweeain_mobile/core/share/web_page.dart';
import 'package:shweeain_mobile/features/messages/data/messaging_live.dart';
import 'package:shweeain_mobile/features/messages/ui/thread_page.dart';

import '../../helpers/fake_api.dart';
import '../../helpers/fake_auth.dart';
import '../../helpers/test_app.dart';

/// Messaging, contact reveal and sharing (FR-MSG-01..03, FR-SHR-01; Phase 17).
IconData get _shareSign =>
    defaultTargetPlatform == TargetPlatform.iOS ? Icons.ios_share_outlined : Icons.share_outlined;

void main() {
  FakeApi api0() => FakeApi(listings: [syntheticItem(1)], details: {listingId(1): syntheticDetail(1)});

  Future<FakeApi> open(
    WidgetTester tester, {
    bool signedIn = true,
    FakeApi? api,
    List<Override> overrides = const [],
  }) async {
    final fake = api ?? api0();
    await pumpApp(
      tester,
      start: AppRoutes.search,
      api: fake,
      size: const Size(400, 1600),
      tokenStore: MemoryTokenStore(refreshToken: signedIn ? 'stored' : null),
      overrides: overrides,
    );
    return fake;
  }

  Future<void> tapAndSettle(WidgetTester tester, Finder finder) async {
    await tester.tap(finder);
    await tester.pumpAndSettle();
  }

  Future<void> openMessages(WidgetTester tester) => tapAndSettle(tester, find.text('Messages').last);

  List<String> posts(FakeApi api) => [for (final (path, _) in api.messaging.sent) path];

  group('conversations', () {
    test('a message about your own ad says why it is refused', () {
      final l10n = lookupAppLocalizations(const Locale('en'));
      const refused = ApiException(ApiFailure.conflict, status: 409, code: 'messaging.own_subject');
      expect(messagingError(l10n, refused), 'This is your own ad, so you cannot contact yourself about it.');
    });

    testWidgets('signed out, the tab asks to sign in and calls nothing', (tester) async {
      final api = await open(tester, signedIn: false);
      await openMessages(tester);
      expect(
        find.text('Sign in to message advertisers and people looking for rooms. Messaging is free.'),
        findsOneWidget,
      );
      expect(api.requests.where((r) => r.url.path.startsWith('/messaging/')), isEmpty);
      expect(api.live.connections, isEmpty);
    });

    testWidgets('lists conversations with unread counts; opening one shows it and marks it read', (tester) async {
      final api = api0();
      final c = api.messaging.addConversation(
        texts: ['Is the room free?', 'Yes, from January.'],
        mine: [true, false],
        unread: 1,
      );
      final convId = c['id']! as String;
      await open(tester, api: api);
      // The tab badge shows the unread total before the tab is opened.
      expect(find.text('1'), findsWidgets);

      await openMessages(tester);
      expect(find.text('Common room near Bishan'), findsOneWidget);
      expect(find.text('Yes, from January.'), findsOneWidget);
      expect(find.bySemanticsLabel(RegExp('1 unread message')), findsNWidgets(2), reason: 'the row and the tab');

      await tapAndSettle(tester, find.text('Common room near Bishan'));
      expect(find.text('Is the room free?'), findsOneWidget);
      expect(find.textContaining('Never pay a deposit or rent'), findsOneWidget);
      expect(posts(api), contains('/messaging/v1/conversations/$convId/read'));
      expect(api.messaging.unread, 0);

      await tester.pageBack();
      await tester.pumpAndSettle();
      expect(find.bySemanticsLabel(RegExp('1 unread message')), findsNothing);
    });

    testWidgets('empty list explains how to start', (tester) async {
      await open(tester);
      await openMessages(tester);
      expect(find.text('No messages yet'), findsOneWidget);
    });

    testWidgets('a long press removes a conversation from the list', (tester) async {
      final api = api0();
      api.messaging.addConversation();
      await open(tester, api: api);
      await openMessages(tester);
      await tester.longPress(find.text('Common room near Bishan'));
      await tester.pumpAndSettle();
      await tapAndSettle(tester, find.text('Remove from list'));
      expect(find.text('Common room near Bishan'), findsNothing);
      expect(find.text('No messages yet'), findsOneWidget);
      expect(posts(api).single, endsWith('/hide'));
    });

    testWidgets('a conversation can be pinned to the top and unpinned, from the list and from the chat', (
      tester,
    ) async {
      final api = api0();
      api.messaging.addConversation(titleEn: 'Old room', texts: ['Old'], at: '2026-12-01T02:00:00Z');
      final middle = api.messaging.addConversation(titleEn: 'Middle room', texts: ['Mid'], at: '2026-12-10T02:00:00Z');
      api.messaging.addConversation(titleEn: 'New room', texts: ['New'], at: '2026-12-20T02:00:00Z');
      await open(tester, api: api);
      await openMessages(tester);
      List<String> order() {
        final rooms = ['Old room', 'Middle room', 'New room'];
        return rooms..sort((a, b) => tester.getTopLeft(find.text(a)).dy.compareTo(tester.getTopLeft(find.text(b)).dy));
      }

      expect(order(), ['New room', 'Middle room', 'Old room']);
      expect(find.bySemanticsLabel(RegExp('Pinned')), findsNothing);

      await tester.longPress(find.text('Old room'));
      await tester.pumpAndSettle();
      await tapAndSettle(tester, find.text('Pin to the top'));
      expect(order(), ['Old room', 'New room', 'Middle room']);
      expect(find.byIcon(Icons.push_pin), findsOneWidget);
      expect(find.bySemanticsLabel(RegExp('Pinned')), findsOneWidget);

      // A message elsewhere does not pass the pinned one.
      api.live.push('message', {
        'id': '00000000-0000-7000-8100-0000000000ff',
        'conversationId': middle['id'],
        'seq': 2,
        'mine': false,
        'body': 'News',
        'sentAt': '2026-12-21T02:00:00Z',
      });
      await tester.pumpAndSettle();
      expect(order(), ['Old room', 'Middle room', 'New room']);

      await tapAndSettle(tester, find.text('Old room'));
      await tapAndSettle(tester, find.byTooltip('More actions'));
      await tapAndSettle(tester, find.text('Unpin from the top'));
      await tapAndSettle(tester, find.byTooltip('Back'));
      expect(order().last, 'Old room');
      expect(find.byIcon(Icons.push_pin), findsNothing);
    });

    testWidgets('one pin too many is explained', (tester) async {
      final api = api0();
      api.messaging.maxPinned = 0;
      api.messaging.addConversation();
      await open(tester, api: api);
      await openMessages(tester);
      await tester.longPress(find.text('Common room near Bishan'));
      await tester.pumpAndSettle();
      await tapAndSettle(tester, find.text('Pin to the top'));
      expect(find.text('You cannot pin any more chats. Unpin one first.'), findsOneWidget);
      expect(find.byIcon(Icons.push_pin), findsNothing);
    });

    testWidgets('a starred message is found again in its chat, however old, and its star can be removed', (
      tester,
    ) async {
      final api = api0();
      api.messaging
        ..messagePageSize = 20
        ..addConversation(
          texts: [for (var i = 1; i <= 90; i++) i == 5 ? 'Block 1, Example Road' : 'Line $i\nand more'],
        );
      await open(tester, api: api);
      await openMessages(tester);

      // Nothing yet: the page says how.
      await tapAndSettle(tester, find.byTooltip('Starred messages'));
      expect(find.text('No starred messages yet'), findsOneWidget);
      await tapAndSettle(tester, find.byTooltip('Back'));

      await tapAndSettle(tester, find.text('Common room near Bishan'));
      await tester.longPress(find.text('Line 90\nand more'));
      await tester.pumpAndSettle();
      await tapAndSettle(tester, find.text('Add a star'));
      expect(
        find.byWidgetPredicate((w) => w is Semantics && (w.properties.value ?? '').startsWith('With a star')),
        findsOneWidget,
      );
      api.messaging.messages.values.single[4]
        ..['starred'] = true
        ..['starredAt'] = 1 << 40;
      await tapAndSettle(tester, find.byTooltip('Back'));

      await tapAndSettle(tester, find.byTooltip('Starred messages'));
      expect(
        tester.getTopLeft(find.text('Block 1, Example Road')).dy,
        lessThan(tester.getTopLeft(find.text('Line 90\nand more')).dy),
      );
      await tapAndSettle(tester, find.text('Block 1, Example Road'));
      expect(find.byType(ThreadPage), findsOneWidget);
      final y = tester.getCenter(find.text('Block 1, Example Road')).dy;
      expect(y, inInclusiveRange(200, 1400));

      // The star taken away in the chat is gone from the list on the way back; the other one goes there.
      await tester.longPress(find.text('Block 1, Example Road'));
      await tester.pumpAndSettle();
      await tapAndSettle(tester, find.text('Remove the star'));
      await tapAndSettle(tester, find.byTooltip('Back'));
      expect(find.text('Block 1, Example Road'), findsNothing);
      await tapAndSettle(tester, find.byTooltip('Remove the star'));
      expect(find.text('No starred messages yet'), findsOneWidget);
      expect(api.messaging.messages.values.single.where((m) => m['starred'] == true), isEmpty);
    });

    testWidgets('a star that cannot be saved is taken back and says so; more stars load on request', (tester) async {
      final api = api0();
      api.messaging
        ..pageSize = 1
        ..addConversation(texts: ['First', 'Second']);
      for (final (i, m) in api.messaging.messages.values.single.indexed) {
        m
          ..['starred'] = i == 0
          ..['starredAt'] = i;
      }

      await open(tester, api: api);
      await openMessages(tester);
      await tapAndSettle(tester, find.text('Common room near Bishan'));
      api.messaging.refuseNextSend = 'messaging.conflict';
      await tester.longPress(find.text('Second'));
      await tester.pumpAndSettle();
      await tapAndSettle(tester, find.text('Add a star'));
      expect(find.text('That did not work. Try again.'), findsOneWidget);
      expect(find.byIcon(Icons.star), findsOneWidget);

      api.messaging.messages.values.single[1]['starred'] = true;
      await tapAndSettle(tester, find.byTooltip('Back'));
      await tapAndSettle(tester, find.byTooltip('Starred messages'));
      expect(find.text('Second'), findsOneWidget);
      expect(find.text('First'), findsNothing);
      await tapAndSettle(tester, find.text('Show earlier messages'));
      expect(find.text('First'), findsOneWidget);
      expect(find.text('Show earlier messages'), findsNothing);
    });

    testWidgets('a conversation about a room request is named without the other person', (tester) async {
      final api = api0();
      api.messaging.addConversation(kind: 'wanted_request', role: 'owner', titleEn: null, titleMy: null);
      await open(tester, api: api);
      await openMessages(tester);
      expect(find.text('Your room request'), findsOneWidget);
    });
  });

  group('thread', () {
    Future<(FakeApi, String)> openThread(WidgetTester tester, {bool canSend = true}) async {
      final api = api0();
      final c = api.messaging.addConversation(texts: ['Hello'], canSend: canSend);
      await open(tester, api: api);
      await openMessages(tester);
      await tapAndSettle(tester, find.text('Common room near Bishan'));
      return (api, c['id']! as String);
    }

    testWidgets('every message of the other person gets answers to tap; the person sends them', (tester) async {
      final api = api0();
      api.messaging.addConversation(
        role: 'owner',
        subjectId: listingId(1),
        texts: ['Can I cook at home?'],
        mine: [false],
      );
      await open(tester, api: api);
      await openMessages(tester);
      await tapAndSettle(tester, find.text('Common room near Bishan'));
      // The ad's own words first.
      await tapAndSettle(tester, find.text('Cooking: Light cooking'));
      expect(tester.widget<TextField>(find.byType(TextField)).controller!.text, 'Cooking: Light cooking');
      expect(find.text('When would you like to come?'), findsNothing);
      expect(api.messaging.sent, isEmpty);

      // Emptied: they are there again. Sent: nothing to answer any more.
      await tester.enterText(find.byType(TextField), '');
      await tester.pumpAndSettle();
      await tester.ensureVisible(find.text('When would you like to come?'));
      await tester.pumpAndSettle();
      await tapAndSettle(tester, find.text('When would you like to come?'));
      await tapAndSettle(tester, find.byTooltip('Send'));
      expect(api.messaging.sent.last.$2['body'], 'When would you like to come?');
      expect(find.text('Cooking: Light cooking'), findsNothing);
    });

    testWidgets('who looks for a room gets other answers, and the ad is not loaded for them', (tester) async {
      final api = api0();
      api.messaging.addConversation(
        subjectId: listingId(1),
        texts: ['Hello', 'Please transfer the deposit today.'],
        mine: [true, false],
      );
      await open(tester, api: api);
      await openMessages(tester);
      await tapAndSettle(tester, find.text('Common room near Bishan'));
      expect(find.text('I would like to see the room first.'), findsOneWidget);
      expect(find.text('Yes, the room is still available.'), findsNothing);
      expect(api.requests.where((r) => r.url.path.startsWith('/listings/v1/listings/')), isEmpty);
    });

    testWidgets('sends a message and shows it; the composer empties', (tester) async {
      final (api, id) = await openThread(tester);
      await tester.enterText(find.byType(TextField), '  Can I view it on Saturday?  ');
      await tapAndSettle(tester, find.byTooltip('Send'));
      expect(find.text('Can I view it on Saturday?'), findsOneWidget);
      final (path, body) = api.messaging.sent.last;
      expect(path, '/messaging/v1/conversations/$id/messages');
      expect(body, {'body': 'Can I view it on Saturday?'});
      expect(tester.widget<TextField>(find.byType(TextField)).controller!.text, isEmpty);
    });

    testWidgets('a long press offers a reply, which quotes the message above the field and in the sent one', (
      tester,
    ) async {
      final (api, id) = await openThread(tester);
      final hello = api.messaging.messages[id]!.first['id'];
      Future<void> reply() async {
        await tester.longPress(find.text('Hello'));
        await tester.pumpAndSettle();
        await tapAndSettle(tester, find.text('Reply'));
      }

      await reply();
      expect(find.text('The other person: Hello'), findsOneWidget);
      await tapAndSettle(tester, find.byTooltip('Cancel the reply'));
      expect(find.text('The other person: Hello'), findsNothing);

      await reply();
      await tester.enterText(find.byType(TextField), 'Hi there');
      api.messaging.refuseNextSend = 'messaging.conflict';
      await tapAndSettle(tester, find.byTooltip('Send'));
      expect(find.byTooltip('Cancel the reply'), findsOneWidget, reason: 'a failed send keeps the text and the quote');
      await tester.pump(const Duration(seconds: 5)); // the error message, which covers the button, goes
      await tester.pumpAndSettle();
      await tapAndSettle(tester, find.byTooltip('Send'));
      expect(api.messaging.sent.last.$1, '/messaging/v1/conversations/$id/messages');
      expect(api.messaging.sent.last.$2, {'body': 'Hi there', 'replyToId': hello});
      expect(find.byTooltip('Cancel the reply'), findsNothing);
      expect(find.text('The other person: Hello'), findsOneWidget);
    });

    testWidgets('a reaction shows at once, is taken back by choosing it again, and put back when it fails', (
      tester,
    ) async {
      final (api, id) = await openThread(tester);
      final path = '/messaging/v1/conversations/$id/messages/${api.messaging.messages[id]!.first['id']}/reaction';
      Future<void> react(String emoji) async {
        await tester.longPress(find.text('Hello'));
        await tester.pumpAndSettle();
        await tapAndSettle(tester, find.bySemanticsLabel('React with $emoji'));
      }

      await react('👍');
      expect(api.messaging.sent.last.$1, path);
      expect(api.messaging.sent.last.$2, {'reaction': 'like'});
      expect(find.bySemanticsLabel('You: 👍'), findsOneWidget);

      api.messaging.refuseNextSend = 'messaging.blocked';
      await react('😢');
      expect(find.text('You cannot message this person.'), findsOneWidget);
      expect(find.bySemanticsLabel('You: 👍'), findsOneWidget);

      await react('👍');
      expect(api.messaging.sent.last.$1, path);
      expect(api.messaging.sent.last.$2, {'reaction': null});
      expect(find.bySemanticsLabel('You: 👍'), findsNothing);
    });

    testWidgets('copy puts the text on the clipboard; delete for me asks first and removes it here', (tester) async {
      String? copied;
      tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(SystemChannels.platform, (call) async {
        if (call.method == 'Clipboard.setData') {
          copied = (call.arguments as Map)['text'] as String;
        }
        return null;
      });
      final (api, id) = await openThread(tester);
      final messageId = api.messaging.messages[id]!.first['id'];
      await tester.longPress(find.text('Hello'));
      await tester.pumpAndSettle();
      await tapAndSettle(tester, find.text('Copy'));
      expect(copied, 'Hello');

      Future<void> delete() async {
        await tester.longPress(find.text('Hello'));
        await tester.pumpAndSettle();
        await tapAndSettle(tester, find.text('Delete for me'));
      }

      await delete();
      expect(find.text('You will not see it any more. The other person still can.'), findsOneWidget);
      await tapAndSettle(tester, find.text('Cancel'));
      expect(find.text('Hello'), findsOneWidget);
      await delete();
      await tapAndSettle(tester, find.widgetWithText(FilledButton, 'Delete for me'));
      expect(posts(api).last, '/messaging/v1/conversations/$id/messages/$messageId/hide');
      expect(find.text('Hello'), findsNothing);
      await tester.pageBack();
      await tester.pumpAndSettle();
      expect(find.text('Common room near Bishan'), findsOneWidget);
      expect(find.text('Hello'), findsNothing);
    });

    testWidgets('one\'s own message can be edited; what was being written before comes back', (tester) async {
      final api = FakeApi();
      final c = api.messaging.addConversation(texts: ['Is it fre?', 'Yes'], mine: [true, false]);
      final mine = api.messaging.messages[c['id']]!.first;
      api.messaging.messages[c['id']]!.last['replyTo'] = {'id': mine['id'], 'mine': true, 'body': 'Is it fre?'};
      await pumpApp(
        tester,
        api: api,
        tokenStore: MemoryTokenStore(refreshToken: 'stored'),
      );
      await openMessages(tester);
      await tapAndSettle(tester, find.text('Common room near Bishan'));
      await tester.enterText(find.byType(TextField), 'Half a mess');

      Future<void> edit() async {
        await tester.longPress(find.text('Is it fre?'));
        await tester.pumpAndSettle();
        await tapAndSettle(tester, find.text('Edit'));
      }

      String field() => tester.widget<TextField>(find.byType(TextField)).controller!.text;
      await edit();
      expect(field(), 'Is it fre?');
      expect(find.text('Edit message: Is it fre?'), findsOneWidget);
      await tapAndSettle(tester, find.byTooltip('Stop editing'));
      expect(field(), 'Half a mess');

      await edit();
      await tester.enterText(find.byType(TextField), 'Is it free?');
      api.messaging.refuseNextSend = 'messaging.edit_closed';
      await tapAndSettle(tester, find.byTooltip('Save'));
      expect(find.text('This message can no longer be edited.'), findsOneWidget);
      expect(field(), 'Is it free?');
      await tester.pump(const Duration(seconds: 5));
      await tester.pumpAndSettle();
      await tapAndSettle(tester, find.byTooltip('Save'));
      expect(api.messaging.sent.last.$1, '/messaging/v1/conversations/${c['id']}/messages/${mine['id']}');
      expect(api.messaging.sent.last.$2, {'body': 'Is it free?'});
      expect(find.text('Is it free?'), findsOneWidget);
      expect(find.text('You: Is it free?'), findsOneWidget, reason: 'the quote changes too');
      expect(find.textContaining('· Edited'), findsOneWidget);
      expect(field(), 'Half a mess');
    });

    testWidgets('one\'s own message can be deleted for everyone and leaves a note', (tester) async {
      final api = FakeApi();
      final c = api.messaging.addConversation(texts: ['Hello', 'My number is 1'], mine: [false, true]);
      final mine = api.messaging.messages[c['id']]!.last;
      await pumpApp(
        tester,
        api: api,
        tokenStore: MemoryTokenStore(refreshToken: 'stored'),
      );
      await openMessages(tester);
      await tapAndSettle(tester, find.text('Common room near Bishan'));

      // The other person's message: neither edit nor delete for everyone.
      await tester.longPress(find.text('Hello'));
      await tester.pumpAndSettle();
      expect(find.text('Edit'), findsNothing);
      expect(find.text('Delete for everyone'), findsNothing);
      await tester.tapAt(const Offset(200, 50));
      await tester.pumpAndSettle();

      await tester.longPress(find.text('My number is 1'));
      await tester.pumpAndSettle();
      await tapAndSettle(tester, find.text('Delete for everyone'));
      expect(find.text('Delete this message for both of you?'), findsOneWidget);
      await tapAndSettle(tester, find.widgetWithText(FilledButton, 'Delete for everyone'));
      expect(api.messaging.sent.last.$1, '/messaging/v1/conversations/${c['id']}/messages/${mine['id']}');
      expect(api.messaging.sent.last.$2, {'method': 'DELETE'});
      expect(find.text('My number is 1'), findsNothing);
      expect(find.text('This message was deleted'), findsOneWidget);

      // The note itself can only be removed.
      await tester.longPress(find.text('This message was deleted'));
      await tester.pumpAndSettle();
      expect(find.text('Delete for me'), findsOneWidget);
      for (final gone in ['Reply', 'Edit', 'Copy', 'Delete for everyone']) {
        expect(find.text(gone), findsNothing);
      }

      await tester.tapAt(const Offset(200, 50));
      await tester.pumpAndSettle();
      await tapAndSettle(tester, find.byType(BackButton));
      expect(find.text('This message was deleted'), findsOneWidget, reason: 'the preview in the list');
    });

    testWidgets('after the time for it, editing is not offered', (tester) async {
      final api = FakeApi();
      final c = api.messaging.addConversation(texts: ['Hi there'], mine: [true]);
      api.messaging.messages[c['id']]!.first['editableUntil'] = '2020-01-01T00:00:00Z';
      await pumpApp(
        tester,
        api: api,
        tokenStore: MemoryTokenStore(refreshToken: 'stored'),
      );
      await openMessages(tester);
      await tapAndSettle(tester, find.text('Common room near Bishan'));
      await tester.longPress(find.text('Hi there'));
      await tester.pumpAndSettle();
      expect(find.text('Edit'), findsNothing);
      expect(find.text('Delete for everyone'), findsOneWidget);
    });

    testWidgets('where nobody can write, a message can only be copied or deleted', (tester) async {
      await openThread(tester, canSend: false);
      await tester.longPress(find.text('Hello'));
      await tester.pumpAndSettle();
      expect(find.text('Copy'), findsOneWidget);
      expect(find.text('Delete for me'), findsOneWidget);
      expect(find.text('Reply'), findsNothing);
      expect(find.text('👍'), findsNothing);
    });

    testWidgets('a refused message keeps the text and says why', (tester) async {
      final (api, _) = await openThread(tester);
      api.messaging.refuseNextSend = 'messaging.blocked';
      await tester.enterText(find.byType(TextField), 'Hello again');
      await tapAndSettle(tester, find.byTooltip('Send'));
      expect(find.text('You cannot message this person.'), findsOneWidget);
      expect(tester.widget<TextField>(find.byType(TextField)).controller!.text, 'Hello again');

      api.messaging.refuseNextSend = 'messaging.message_offensive';
      await tapAndSettle(tester, find.byTooltip('Send'));
      expect(find.text('You cannot message this person.'), findsNothing);
      expect(find.textContaining('has a word that is not allowed'), findsOneWidget);
      expect(tester.widget<TextField>(find.byType(TextField)).controller!.text, 'Hello again');
      await tester.enterText(find.byType(TextField), 'Hello');
      await tester.pumpAndSettle();
      expect(find.textContaining('has a word that is not allowed'), findsNothing);
    });

    testWidgets('blocking asks first, then stops sending', (tester) async {
      final (api, id) = await openThread(tester);
      await tapAndSettle(tester, find.byTooltip('More actions'));
      await tapAndSettle(tester, find.text('Block'));
      expect(find.text('Block this person?'), findsOneWidget);
      await tapAndSettle(tester, find.widgetWithText(FilledButton, 'Block'));
      expect(posts(api), contains('/messaging/v1/conversations/$id/block'));
      expect(find.text('You can no longer send messages in this conversation.'), findsOneWidget);
      expect(find.byType(TextField), findsNothing);
    });

    testWidgets('reporting sends the reason and, by default, blocks', (tester) async {
      final (api, id) = await openThread(tester);
      await tapAndSettle(tester, find.byTooltip('More actions'));
      await tapAndSettle(tester, find.text('Report this chat'));
      expect(tester.widget<FilledButton>(find.widgetWithText(FilledButton, 'Report')).onPressed, isNull);
      await tapAndSettle(tester, find.text('Danger or threat'));
      await tapAndSettle(tester, find.widgetWithText(FilledButton, 'Report'));
      final (path, body) = api.messaging.sent.last;
      expect(path, '/messaging/v1/conversations/$id/report');
      expect(body, {'reason': 'danger', 'block': true});
      expect(find.text('Thank you. We will review your report.'), findsOneWidget);
    });

    testWidgets('the person who wrote about an ad can report the ad from the chat; its owner cannot', (tester) async {
      final (api, _) = await openThread(tester);
      final subject = api.messaging.conversations.single['subjectId'];
      await tapAndSettle(tester, find.byTooltip('More actions'));
      await tapAndSettle(tester, find.text('Report this ad'));
      await tapAndSettle(tester, find.text('Scam or fraud'));
      await tapAndSettle(tester, find.text('Send report'));
      final (path, body) = api.reports.sent.single;
      expect(path, '/reports/v1/listings/$subject');
      expect(body, {'reason': 'scam'});
      expect(find.text('Thank you. Our team will review this ad.'), findsOneWidget);
    });

    testWidgets('on one\'s own ad the chat offers only to report the chat', (tester) async {
      final api = api0();
      api.messaging.addConversation(role: 'owner');
      await open(tester, api: api);
      await openMessages(tester);
      await tapAndSettle(tester, find.text('Common room near Bishan'));
      await tapAndSettle(tester, find.byTooltip('More actions'));
      expect(find.text('Report this chat'), findsOneWidget);
      expect(find.text('Report this ad'), findsNothing);
    });

    testWidgets('a blocked conversation shows no composer', (tester) async {
      await openThread(tester, canSend: false);
      expect(find.byType(TextField), findsNothing);
      expect(find.text('You can no longer send messages in this conversation.'), findsOneWidget);
    });
  });

  group('live', () {
    testWidgets('connects to the hub with the token in a header and shows pushed messages and receipts', (
      tester,
    ) async {
      final api = api0();
      final c = api.messaging.addConversation(texts: ['Hello'], mine: [true]);
      final id = c['id']! as String;
      await open(tester, api: api);
      await openMessages(tester);
      await tapAndSettle(tester, find.text('Common room near Bishan'));

      final (url, token) = api.live.connections.last;
      expect(url.toString(), 'wss://api.test/messaging/v1/hub');
      expect(url.query, isEmpty);
      expect(token, isNotEmpty);
      expect(api.live.opened.last.received.first, '{"protocol":"json","version":1}\u001e');

      api.live.push('message', {
        'id': '00000000-0000-7000-8100-00000000ffff',
        'conversationId': id,
        'seq': 2,
        'mine': false,
        'body': 'Pushed reply',
        'sentAt': '2026-12-20T04:00:00Z',
      });
      await tester.pumpAndSettle();
      expect(find.text('Pushed reply'), findsOneWidget);
      // Arriving while open marks it read.
      expect(posts(api).where((p) => p.endsWith('/read')), isNotEmpty);

      api.live.push('read', {'conversationId': id, 'seq': 1});
      await tester.pumpAndSettle();
      expect(find.textContaining('Seen'), findsOneWidget);
    });

    testWidgets('shows the other person\'s reaction, and what was deleted on another device goes', (tester) async {
      final api = api0();
      final c = api.messaging.addConversation(texts: ['Hello', 'Second'], mine: [true, true]);
      final id = c['id']! as String;
      await open(tester, api: api);
      await openMessages(tester);
      await tapAndSettle(tester, find.text('Common room near Bishan'));
      final [first, second] = [for (final m in api.messaging.messages[id]!) m['id']];
      api.live
        ..push('reaction', {'conversationId': id, 'messageId': first, 'myReaction': 'like', 'otherReaction': 'thanks'})
        ..push('reaction', {'conversationId': id, 'messageId': second, 'myReaction': null, 'otherReaction': 'party'})
        ..push('hidden', {'conversationId': id, 'messageId': second});
      await tester.pumpAndSettle();
      expect(find.bySemanticsLabel('You: 👍, The other person: 🙏'), findsOneWidget);
      expect(find.text('Second'), findsNothing);
    });

    testWidgets('after the connection drops, it reconnects and catches up on what arrived meanwhile', (tester) async {
      final api = api0();
      final c = api.messaging.addConversation(texts: ['Hello']);
      final id = c['id']! as String;
      await open(tester, api: api);
      await openMessages(tester);
      await tapAndSettle(tester, find.text('Common room near Bishan'));
      expect(api.live.connections, hasLength(1));

      api.live.opened.single.serverCloses();
      await tester.pump();
      // Sent while there was no connection: no live event will ever announce it.
      api.messaging.messages[id]!.add({
        'id': '00000000-0000-7000-8100-00000000eeee',
        'conversationId': id,
        'seq': 2,
        'mine': false,
        'body': 'Missed while offline',
        'sentAt': '2026-12-20T05:00:00Z',
      });
      c['lastSeq'] = 2;
      await tester.pump(const Duration(seconds: 6));
      await tester.pumpAndSettle();
      expect(api.live.connections, hasLength(2));
      expect(find.text('Missed while offline'), findsOneWidget);
    });

    testWidgets('a repeated live message is shown and counted once', (tester) async {
      final api = api0();
      final c = api.messaging.addConversation(texts: ['Hello']);
      final id = c['id']! as String;
      await open(tester, api: api);
      await openMessages(tester);
      final message = {
        'id': '00000000-0000-7000-8100-00000000dddd',
        'conversationId': id,
        'seq': 2,
        'mine': false,
        'body': 'Once only',
        'sentAt': '2026-12-20T05:00:00Z',
      };
      api.live
        ..push('message', message)
        ..push('message', message);
      await tester.pumpAndSettle();
      expect(find.bySemanticsLabel(RegExp('1 unread message')), findsOneWidget);
    });

    testWidgets('signing out closes the live connection', (tester) async {
      final api = api0();
      await open(tester, api: api);
      await openMessages(tester);
      expect(api.live.opened.single.closed, isFalse);
      final container = ProviderScope.containerOf(tester.element(find.byType(Scaffold).first));
      await container.read(authControllerProvider.notifier).signOut();
      await tester.pumpAndSettle();
      expect(api.live.opened.single.closed, isTrue);
      expect(
        find.text('Sign in to message advertisers and people looking for rooms. Messaging is free.'),
        findsOneWidget,
      );
    });

    for (final connected in [true, false]) {
      testWidgets(
        'in the background (live connection: $connected) nothing is fetched or marked read until the app is back',
        (tester) async {
          final api = api0()..live.refuse = !connected;
          final c = api.messaging.addConversation(texts: ['Hello']);
          final id = c['id']! as String;
          await open(tester, api: api);
          await openMessages(tester);
          await tapAndSettle(tester, find.text('Common room near Bishan'));

          for (final state in [AppLifecycleState.inactive, AppLifecycleState.hidden, AppLifecycleState.paused]) {
            tester.binding.handleAppLifecycleStateChanged(state);
          }
          await tester.pump();
          final requests = api.requests.length;
          final connections = api.live.connections.length;
          final message = {
            'id': '00000000-0000-7000-8100-00000000cccc',
            'conversationId': id,
            'seq': 2,
            'mine': false,
            'body': 'While you were away',
            'sentAt': '2026-12-20T05:00:00Z',
          };
          api.messaging.messages[id]!.add(message);
          c
            ..['lastSeq'] = 2
            ..['unread'] = 1;
          api.live.push('message', message);
          await tester.pump(const Duration(seconds: 90));
          await tester.pump();
          expect(posts(api).where((p) => p.endsWith('/read')), isEmpty);
          expect(api.requests, hasLength(requests));
          expect(api.live.connections, hasLength(connections));

          for (final state in [AppLifecycleState.hidden, AppLifecycleState.inactive, AppLifecycleState.resumed]) {
            tester.binding.handleAppLifecycleStateChanged(state);
          }
          await tester.pumpAndSettle();
          expect(find.text('While you were away'), findsOneWidget);
          expect(posts(api).where((p) => p.endsWith('/read')), hasLength(1));
          expect(api.live.connections, hasLength(connections + 1));
        },
      );
    }

    testWidgets('without a live connection the screens still work', (tester) async {
      final api = api0()..live.refuse = true;
      api.messaging.addConversation();
      await open(tester, api: api);
      await openMessages(tester);
      expect(find.text('Common room near Bishan'), findsOneWidget);
    });
  });

  group('contact', () {
    Future<FakeApi> openDetail(
      WidgetTester tester, {
      bool signedIn = true,
      List<String> channels = const ['in_app_chat'],
      List<String>? shown,
      List<Uri>? opened,
    }) async {
      final api = FakeApi(
        listings: [syntheticItem(1)],
        details: {
          listingId(1): syntheticDetail(
            1,
            changes: {
              'contactChannels': channels,
              if (shown != null)
                'advertiser': {'type': 'owner', 'contactVerified': shown.isNotEmpty, 'contacts': shown},
            },
          ),
        },
      );
      await open(
        tester,
        api: api,
        signedIn: signedIn,
        overrides: [
          if (opened != null)
            openWebPageProvider.overrideWithValue((page) async {
              opened.add(page);
              return true;
            }),
        ],
      );
      await tapAndSettle(tester, find.byType(Card).first);
      return api;
    }

    testWidgets('signed out, the sheet asks to sign in', (tester) async {
      final api = await openDetail(tester, signedIn: false);
      await tapAndSettle(tester, find.text('Contact the advertiser').first);
      expect(find.text('Sign in to message the advertiser or see their contact details.'), findsOneWidget);
      expect(api.requests.where((r) => r.url.path.startsWith('/messaging/')), isEmpty);
    });

    testWidgets('Message starts a conversation about the listing and opens it in the Messages tab', (tester) async {
      final api = await openDetail(tester);
      await tapAndSettle(tester, find.text('Contact the advertiser').first);
      expect(find.text('Show contact details'), findsNothing);
      await tapAndSettle(tester, find.text('Message in the app'));
      expect(find.textContaining('Introduce yourself'), findsOneWidget);

      await tester.enterText(find.byType(TextField), 'Is it still available?');
      await tapAndSettle(tester, find.byTooltip('Send'));
      final (path, body) = api.messaging.sent.first;
      expect(path, '/messaging/v1/conversations');
      expect(body, {'subjectKind': 'listing', 'subjectId': listingId(1), 'body': 'Is it still available?'});
      expect(find.byType(ThreadPage), findsOneWidget);
      expect(find.text('Is it still available?'), findsOneWidget);
    });

    testWidgets(
      'a tap puts a ready-made question into the message, a second tap takes it out; nothing is sent by itself',
      (tester) async {
        final api = await openDetail(tester);
        await tapAndSettle(tester, find.text('Contact the advertiser').first);
        await tapAndSettle(tester, find.text('Message in the app'));
        String written() => tester.widget<TextField>(find.byType(TextField)).controller!.text;
        const available = 'Is the room still available?';
        const cooking = 'Can I cook at home?';

        await tester.enterText(find.byType(TextField), 'Hello.');
        await tapAndSettle(tester, find.text(available));
        await tapAndSettle(tester, find.text(cooking));
        expect(written(), 'Hello. $available $cooking');
        expect(find.byIcon(Icons.check), findsNWidgets(2));

        await tapAndSettle(tester, find.text(available));
        expect(written(), 'Hello. $cooking');
        expect(find.byIcon(Icons.check), findsOneWidget);

        // Changing the sentence in the field makes it the person's own text.
        await tester.enterText(find.byType(TextField), 'Can I cook at home in the evening?');
        await tester.pumpAndSettle();
        expect(find.byIcon(Icons.check), findsNothing);
        expect(api.messaging.sent, isEmpty);

        await tapAndSettle(tester, find.byTooltip('Send'));
        expect(api.messaging.sent.first.$2['body'], 'Can I cook at home in the evening?');
        expect(find.text(available), findsNothing);
      },
    );

    testWidgets('a chosen question shows what the ad already says, and nothing for what it does not say', (
      tester,
    ) async {
      await openDetail(tester);
      await tapAndSettle(tester, find.text('Contact the advertiser').first);
      await tapAndSettle(tester, find.text('Message in the app'));
      expect(find.text('The ad already says'), findsNothing);

      await tapAndSettle(tester, find.text('When can I come and see the room?'));
      expect(find.text('The ad already says'), findsNothing);

      await tapAndSettle(tester, find.text('Can I cook at home?'));
      expect(find.text('The ad already says'), findsOneWidget);
      expect(find.text('Light cooking'), findsOneWidget);
      expect(find.text('2 of 3'), findsNothing);

      for (final question in [
        'Is the room still available?',
        'How many people live in the home?',
        'Are water, electricity and Wi-Fi included in the rent?',
      ]) {
        await tapAndSettle(tester, find.text(question));
      }

      expect(find.text('Jan 15, 2027'), findsOneWidget);
      expect(find.text('2 of 3'), findsOneWidget);
      expect(find.text(r'About S$60 a month, paid separately'), findsOneWidget);

      await tapAndSettle(tester, find.text('Can I cook at home?'));
      expect(find.text('Light cooking'), findsNothing);
    });

    testWidgets('a ready-made question that would make the message too long is not added', (tester) async {
      await openDetail(tester);
      await tapAndSettle(tester, find.text('Contact the advertiser').first);
      await tapAndSettle(tester, find.text('Message in the app'));
      final long = 'a' * maxMessageLength;
      await tester.enterText(find.byType(TextField), long);
      await tapAndSettle(tester, find.text('Can I cook at home?'));
      expect(tester.widget<TextField>(find.byType(TextField)).controller!.text, long);
    });

    testWidgets('Message opens the conversation already started, with its messages; Back returns to the ad', (
      tester,
    ) async {
      final api = await openDetail(tester);
      final c = api.messaging.addConversation(
        subjectId: listingId(1),
        texts: ['Is the room free?', 'Yes, from January.'],
        mine: [true, false],
      );
      await tapAndSettle(tester, find.text('Contact the advertiser').first);
      await tapAndSettle(tester, find.text('Message in the app'));
      expect(find.text('Is the room free?'), findsOneWidget);
      expect(find.text('Yes, from January.'), findsOneWidget);
      expect(find.textContaining('Introduce yourself'), findsNothing);

      await tester.enterText(find.byType(TextField), 'Thank you');
      await tapAndSettle(tester, find.byTooltip('Send'));
      expect(posts(api), contains('/messaging/v1/conversations/${c['id']}/messages'));
      expect(find.text('Thank you'), findsOneWidget);

      await tester.pageBack();
      await tester.pumpAndSettle();
      expect(find.text('Contact the advertiser'), findsWidgets);
    });

    testWidgets('no connection: says so and can be tried again; an older server still lets people write', (
      tester,
    ) async {
      final api = await openDetail(tester);
      api.offlinePaths.add('/messaging/v1/conversations/about');
      await tapAndSettle(tester, find.text('Contact the advertiser').first);
      await tapAndSettle(tester, find.text('Message in the app'));
      expect(find.byType(TextField), findsNothing);

      api
        ..offlinePaths.clear()
        ..messaging.olderServer = true;
      await tapAndSettle(tester, find.text('Try again'));
      expect(find.byType(TextField), findsOneWidget);
    });

    testWidgets('a daily limit is explained and the text is kept', (tester) async {
      final api = await openDetail(tester);
      api.messaging.refuseNextSend = 'messaging.daily_limit';
      await tapAndSettle(tester, find.text('Contact the advertiser').first);
      await tapAndSettle(tester, find.text('Message in the app'));
      await tester.enterText(find.byType(TextField), 'Hi');
      await tapAndSettle(tester, find.byTooltip('Send'));
      expect(find.text('You have started the most conversations allowed today. Try again tomorrow.'), findsOneWidget);
    });

    testWidgets('contact details are shown only after a tap, and can be copied', (tester) async {
      final api = await openDetail(tester, channels: ['in_app_chat', 'whatsapp']);
      api.messaging.contacts[listingId(1)] = [
        {'kind': 'whatsapp', 'value': '+65 8000 0001'},
      ];
      String? copied;
      tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(SystemChannels.platform, (call) async {
        if (call.method == 'Clipboard.setData') {
          copied = (call.arguments as Map)['text'] as String;
        }

        return null;
      });
      addTearDown(() => tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(SystemChannels.platform, null));

      await tapAndSettle(tester, find.text('Contact the advertiser').first);
      expect(find.text('+65 8000 0001'), findsNothing);
      expect(api.requests.where((r) => r.url.path.contains('/contact')), isEmpty);

      await tapAndSettle(tester, find.text('Show contact details'));
      expect(find.text('+65 8000 0001'), findsOneWidget);
      expect(find.text('WhatsApp'), findsWidgets);
      await tapAndSettle(tester, find.byTooltip('Copy'));
      expect(copied, '+65 8000 0001');
    });

    testWidgets(
      'the small share button beside WhatsApp has the share sign of Apple on the iPhone, its own on Android',
      (tester) async {
        await openDetail(tester, channels: ['in_app_chat', 'phone', 'whatsapp'], shown: ['whatsapp'], opened: []);
        expect(find.descendant(of: find.byTooltip('Share'), matching: find.byIcon(_shareSign)), findsOneWidget);
      },
      variant: TargetPlatformVariant.mobile(),
    );

    testWidgets('the WhatsApp button opens a chat with the advertiser that names the ad', (tester) async {
      final opened = <Uri>[];
      final api = await openDetail(
        tester,
        channels: ['in_app_chat', 'phone', 'whatsapp'],
        shown: ['whatsapp'],
        opened: opened,
      );
      api.messaging.contacts[listingId(1)] = [
        {'kind': 'whatsapp', 'value': '+6580000001'},
      ];
      expect(api.requests.where((r) => r.url.path.contains('/contact')), isEmpty);
      expect(find.byTooltip('Share'), findsOneWidget);
      await tapAndSettle(tester, find.text('WhatsApp'));
      expect(opened.single.host, 'wa.me');
      expect(opened.single.path, '/6580000001');
      expect(opened.single.queryParameters['text'], startsWith('Hello, I saw your ad on TohEain: '));

      // The limit is explained, and nothing opens.
      api.messaging.refuseNextSend = 'messaging.daily_limit';
      await tapAndSettle(tester, find.text('WhatsApp'));
      expect(opened, hasLength(1));
      expect(find.byType(SnackBar), findsOneWidget);
    });

    testWidgets('signed out, the WhatsApp button asks to sign in and gets no number', (tester) async {
      final opened = <Uri>[];
      final api = await openDetail(
        tester,
        signedIn: false,
        channels: ['in_app_chat', 'whatsapp'],
        shown: ['whatsapp'],
        opened: opened,
      );
      await tapAndSettle(tester, find.text('WhatsApp'));
      expect(find.text('Sign in to message the advertiser or see their contact details.'), findsOneWidget);
      expect(opened, isEmpty);
      expect(api.requests.where((r) => r.url.path.contains('/contact')), isEmpty);
    });

    testWidgets('contacts that are offered but not confirmed are not offered to look at', (tester) async {
      await openDetail(tester, channels: ['in_app_chat', 'whatsapp'], shown: []);
      expect(find.text('WhatsApp'), findsNothing);
      await tapAndSettle(tester, find.text('Contact the advertiser').first);
      expect(find.text('Message in the app'), findsOneWidget);
      expect(find.text('Show contact details'), findsNothing);
    });

    testWidgets('a listing with nothing to reveal says so', (tester) async {
      final api = await openDetail(tester, channels: ['phone']);
      await tapAndSettle(tester, find.text('Contact the advertiser').first);
      await tapAndSettle(tester, find.text('Show contact details'));
      expect(find.text('No contact details are available for this room.'), findsOneWidget);
      expect(api.requests.where((r) => r.url.path.contains('/contact')), hasLength(1));
    });
  });

  group('room requests', () {
    testWidgets('someone else\'s request offers Message; one\'s own does not', (tester) async {
      final api = api0();
      final other = api.wanted.add();
      final mine = api.wanted.add(mine: true, description: 'My own request.');
      await open(tester, api: api);
      await tapAndSettle(tester, find.byTooltip('Room requests'));
      await tapAndSettle(tester, find.text('Quiet nurse looking for a common room.').first);
      await tapAndSettle(tester, find.text('Message'));
      expect(find.text('Is the room still available?'), findsNothing);
      await tapAndSettle(tester, find.text('Would you like to come and see the room?'));
      expect(find.widgetWithText(TextField, 'Would you like to come and see the room?'), findsOneWidget);
      await tester.enterText(find.byType(TextField), 'I have a room near you.');
      await tapAndSettle(tester, find.byTooltip('Send'));
      expect(api.messaging.sent.first.$2, {
        'subjectKind': 'wanted_request',
        'subjectId': other,
        'body': 'I have a room near you.',
      });
      expect(mine, isNotEmpty);
    });
  });

  group('accessibility (NFR-ACC-01)', () {
    for (final locale in const [Locale('en'), Locale('my')]) {
      for (final mode in const [ThemeMode.light, ThemeMode.dark]) {
        testWidgets('conversations and a thread: ${locale.languageCode} ${mode.name}', (tester) async {
          final handle = tester.ensureSemantics();
          final api = api0();
          final c = api.messaging.addConversation(
            texts: ['Hello', 'Hi'],
            mine: [true, false],
            unread: 1,
            otherReadSeq: 1,
          );
          c['pinned'] = true;
          api.messaging.messages[c['id']]!.last
            ..['starred'] = true
            ..['starredAt'] = 1;
          await pumpApp(
            tester,
            start: AppRoutes.search,
            api: api,
            locale: locale,
            themeMode: mode,
            tokenStore: MemoryTokenStore(refreshToken: 'stored'),
          );
          await tapAndSettle(tester, find.byType(NavigationDestination).at(3));
          await expectLater(tester, meetsGuideline(androidTapTargetGuideline));
          await expectLater(tester, meetsGuideline(labeledTapTargetGuideline));
          await expectLater(tester, meetsGuideline(textContrastGuideline));
          await tapAndSettle(tester, find.byType(ListTile).first);
          final texts = AppLocalizations.of(tester.element(find.byType(ThreadPage)));
          expect(find.text(texts.messagesAskViewing), findsOneWidget);
          await expectLater(tester, meetsGuideline(androidTapTargetGuideline));
          await expectLater(tester, meetsGuideline(labeledTapTargetGuideline));
          await expectLater(tester, meetsGuideline(textContrastGuideline));

          // The starred messages.
          unawaited(GoRouter.of(tester.element(find.byType(ThreadPage))).push(AppRoutes.starred));
          await tester.pumpAndSettle();
          expect(find.text('Hi'), findsOneWidget);
          await expectLater(tester, meetsGuideline(androidTapTargetGuideline));
          await expectLater(tester, meetsGuideline(labeledTapTargetGuideline));
          await expectLater(tester, meetsGuideline(textContrastGuideline));
          await tester.tap(find.byType(BackButton).last);
          await tester.pumpAndSettle();

          // The first message, with a ready-made question chosen.
          unawaited(GoRouter.of(tester.element(find.byType(ThreadPage))).push('/compose/listing/${listingId(1)}'));
          await tester.pumpAndSettle();
          await tapAndSettle(
            tester,
            find.text(AppLocalizations.of(tester.element(find.byType(TextField))).messagesAskAvailable),
          );
          await expectLater(tester, meetsGuideline(androidTapTargetGuideline));
          await expectLater(tester, meetsGuideline(labeledTapTargetGuideline));
          await expectLater(tester, meetsGuideline(textContrastGuideline));
          handle.dispose();
        });
      }
    }
  });

  group('sharing', () {
    testWidgets('with the website set up, sharing shows a QR code and shares the link', (tester) async {
      final sharer = _FakeSharer();
      final api = api0();
      await pumpApp(
        tester,
        start: AppRoutes.search,
        api: api,
        size: const Size(400, 1600),
        overrides: [
          sharerProvider.overrideWithValue(sharer),
          shareLinksProvider.overrideWithValue(ShareLinks(webBaseUrl: Uri.parse('https://www.example/'))),
        ],
      );
      await tapAndSettle(tester, find.byType(Card).first);
      await tapAndSettle(tester, find.text('Share'));
      expect(find.text('Share this room'), findsOneWidget);
      expect(find.bySemanticsLabel(RegExp('QR code of the link to this room')), findsOneWidget);
      await tapAndSettle(tester, find.text('Share link'));
      expect(
        sharer.shared.single,
        'Synthetic room 1, S\$801 a month (whole room)\nhttps://www.example/en/listings/${listingId(1)}',
      );
    });

    testWidgets('the iPhone shows the share sign of Apple, Android its own', (tester) async {
      await pumpApp(
        tester,
        start: AppRoutes.search,
        api: api0(),
        size: const Size(400, 1600),
        overrides: [shareLinksProvider.overrideWithValue(ShareLinks(webBaseUrl: Uri.parse('https://www.example/')))],
      );
      await tapAndSettle(tester, find.byType(Card).first);
      expect(find.widgetWithIcon(OutlinedButton, _shareSign), findsOneWidget);
      await tapAndSettle(tester, find.text('Share'));
      expect(find.widgetWithIcon(FilledButton, _shareSign), findsOneWidget);
    }, variant: TargetPlatformVariant.mobile());
  });

  test('the live session ignores pings, unknown frames and bad JSON, and ends when the server closes', () async {
    final sockets = FakeLiveSockets();
    final session = await LiveSession.connect(sockets, Uri.parse('http://localhost:5000/'), 'token');
    expect(sockets.connections.single.$1.toString(), 'ws://localhost:5000/messaging/v1/hub');
    final events = <LiveEvent>[];
    final done = session.events.listen(events.add).asFuture<void>();
    sockets.opened.single.serverSends(
      '{"type":6}\u001e{"type":1,"target":"other","arguments":[1]}\u001enot json\u001e',
    );
    sockets.push('read', {'conversationId': 'c', 'seq': 3});
    sockets.opened.single.serverSends('{"type":7}\u001e');
    await done;
    expect(events.single, isA<LiveRead>().having((e) => e.seq, 'seq', 3));
    expect(sockets.opened.single.closed, isTrue);
  });
}

class _FakeSharer implements Sharer {
  final List<String> shared = [];

  @override
  Future<void> shareText(String text, {String? subject, Rect? origin}) async => shared.add(text);
}
