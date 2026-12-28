import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

import '../../helpers/fake_api.dart';
import '../../helpers/fake_auth.dart';
import '../../helpers/test_app.dart';

/// "Blocked people" in the Account tab: who is blocked, and undoing it (K-134).
void main() {
  late FakeApi api;
  setUp(() => api = FakeApi());

  Future<void> tapAndSettle(WidgetTester tester, Finder finder) async {
    await tester.tap(finder);
    await tester.pumpAndSettle();
  }

  Future<void> open(WidgetTester tester) async {
    await pumpApp(
      tester,
      api: api,
      size: const Size(400, 2400),
      tokenStore: MemoryTokenStore(refreshToken: 'stored'),
    );
    await tapAndSettle(tester, find.text('Account').last);
    await tapAndSettle(tester, find.text('Blocked people'));
  }

  testWidgets('says who each person is by the conversation, also when none is known', (tester) async {
    api.profile
      ..addBlock(1)
      ..addBlock(2, role: 'owner', titleEn: 'My own room')
      ..addBlock(3, kind: 'wanted_request', titleEn: null)
      ..addBlock(4, kind: 'wanted_request', role: 'owner', titleEn: null)
      ..addBlock(5, kind: null);
    await open(tester);
    for (final text in [
      'Common room near Bishan',
      'The person who posted this ad',
      'My own room',
      'A person who wrote to you about this ad',
      'Room request',
      'The person looking for a room',
      'Your room request',
      'A person who wrote to you about your request',
      'Blocked person',
    ]) {
      expect(find.text(text), findsOneWidget, reason: text);
    }

    expect(find.textContaining('Blocked on'), findsNWidgets(5));
    // Without a conversation there is nothing to open.
    expect(find.text('See messages'), findsNWidgets(4));
  });

  testWidgets('unblocking asks first, then removes the person from the list', (tester) async {
    api.profile
      ..addBlock(1)
      ..addBlock(2, titleEn: 'Another room');
    await open(tester);
    await tapAndSettle(tester, find.text('Unblock').first);
    await tapAndSettle(tester, find.text('Cancel'));
    expect(api.profile.unblocked, isEmpty);

    await tapAndSettle(tester, find.text('Unblock').first);
    expect(find.text('Unblock this person?'), findsOneWidget);
    await tapAndSettle(tester, find.text('Unblock').last);
    expect(api.profile.unblocked, hasLength(1));
    expect(find.text('Unblocked.'), findsOneWidget);
    expect(find.text('Common room near Bishan'), findsNothing);
    expect(find.text('Another room'), findsOneWidget);
  });

  testWidgets('a block undone on another device just disappears', (tester) async {
    api.profile.addBlock(1);
    await open(tester);
    api.profile.blocks.clear();
    await tapAndSettle(tester, find.text('Unblock'));
    await tapAndSettle(tester, find.text('Unblock').last);
    expect(find.text('Unblocked.'), findsOneWidget);
    expect(find.text('You have not blocked anyone'), findsOneWidget);
  });

  testWidgets('without a connection the person stays blocked and the page says why', (tester) async {
    api.profile.addBlock(1);
    await open(tester);
    api.offline = true;
    await tapAndSettle(tester, find.text('Unblock'));
    await tapAndSettle(tester, find.text('Unblock').last);
    expect(find.text('Unblocked.'), findsNothing);
    expect(find.byType(SnackBar), findsOneWidget);
    expect(find.text('Common room near Bishan'), findsOneWidget);
  });

  testWidgets('the conversation opens from the list, and can be written in again after unblocking', (tester) async {
    final c = api.messaging.addConversation(canSend: false);
    api.profile.addBlock(1, conversationId: c['id']! as String);
    await open(tester);
    await tapAndSettle(tester, find.text('See messages'));
    expect(find.text('You can no longer send messages in this conversation.'), findsOneWidget);
    await tester.pageBack();
    await tester.pumpAndSettle();

    await tapAndSettle(tester, find.text('Unblock'));
    c['canSend'] = true;
    await tapAndSettle(tester, find.text('Unblock').last);
    await tapAndSettle(tester, find.text('Messages').last);
    await tapAndSettle(tester, find.text('Common room near Bishan'));
    expect(find.byType(TextField), findsOneWidget);
  });

  testWidgets('nobody blocked: the page says how to block', (tester) async {
    await open(tester);
    expect(find.text('You have not blocked anyone'), findsOneWidget);
    expect(find.textContaining('choose Block from the menu'), findsOneWidget);
  });
}
