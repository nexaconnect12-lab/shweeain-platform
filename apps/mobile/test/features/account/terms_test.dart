import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shweeain_mobile/core/api/terms_gate.dart';
import 'package:shweeain_mobile/core/share/share_links.dart';
import 'package:shweeain_mobile/core/share/web_page.dart';

import '../../helpers/fake_api.dart';
import '../../helpers/fake_auth.dart';
import '../../helpers/test_app.dart';

/// The terms of use before the first post or message (ADR-0031, K-200).
void main() {
  Future<void> tapAndSettle(WidgetTester tester, Finder finder) async {
    await tester.tap(finder);
    await tester.pumpAndSettle();
  }

  /// A conversation with a typed message, on a server that requires the terms.
  Future<FakeApi> typeMessage(WidgetTester tester, {List<Uri>? opened}) async {
    final api = FakeApi();
    api.profile.termsVersion = 3;
    api.messaging.addConversation(texts: ['Is the room free?'], mine: [false]);
    await pumpApp(
      tester,
      api: api,
      size: const Size(400, 1600),
      tokenStore: MemoryTokenStore(refreshToken: 'stored'),
      overrides: [
        shareLinksProvider.overrideWithValue(ShareLinks(webBaseUrl: Uri.parse('https://www.example/'))),
        openWebPageProvider.overrideWithValue((page) async {
          opened?.add(page);
          return true;
        }),
      ],
    );
    await tapAndSettle(tester, find.text('Messages').last);
    await tapAndSettle(tester, find.byType(ListTile).first);
    await tester.enterText(find.byType(TextField), 'Yes, from January.');
    await tester.pumpAndSettle();
    expect(find.text('Terms of use'), findsNothing); // reading and typing need nothing
    await tapAndSettle(tester, find.byIcon(Icons.send));
    return api;
  }

  Iterable<Object> sent(FakeApi api) => api.messaging.sent.where((s) => s.$1.endsWith('/messages'));

  testWidgets('accepting sends the waiting message and is not asked for again', (tester) async {
    final opened = <Uri>[];
    final api = await typeMessage(tester, opened: opened);
    expect(find.text('Terms of use'), findsOneWidget);
    expect(sent(api), isEmpty);

    await tapAndSettle(tester, find.text('Read the full terms'));
    expect(opened, [Uri.parse('https://www.example/en/terms')]);

    final accept = find.widgetWithText(FilledButton, 'Accept');
    expect(tester.widget<FilledButton>(accept).onPressed, isNull); // only after ticking
    await tapAndSettle(tester, find.byType(CheckboxListTile));
    await tapAndSettle(tester, accept);

    expect(api.profile.acceptedTerms, 3);
    expect(find.text('Terms of use'), findsNothing);
    expect(sent(api), hasLength(1));

    await tester.enterText(find.byType(TextField), 'See you then.');
    await tester.pumpAndSettle();
    await tapAndSettle(tester, find.byIcon(Icons.send));
    expect(find.text('Terms of use'), findsNothing);
    expect(sent(api), hasLength(2));
  });

  testWidgets('"Not now" sends nothing, keeps the text and says why', (tester) async {
    final api = await typeMessage(tester);
    await tapAndSettle(tester, find.text('Not now'));
    expect(find.text('Terms of use'), findsNothing);
    expect(sent(api), isEmpty);
    expect(api.profile.acceptedTerms, isNull);
    expect(find.text('Yes, from January.'), findsOneWidget);
    expect(find.text('Accept the terms of use first. Try again to see them.'), findsOneWidget);
  });

  testWidgets('terms that changed meanwhile are loaded and asked for again', (tester) async {
    final api = await typeMessage(tester);
    api.profile.termsVersion = 4;
    await tapAndSettle(tester, find.byType(CheckboxListTile));
    await tapAndSettle(tester, find.widgetWithText(FilledButton, 'Accept'));
    expect(api.profile.acceptedTerms, isNull);
    expect(tester.widget<CheckboxListTile>(find.byType(CheckboxListTile)).value, isFalse);

    await tapAndSettle(tester, find.byType(CheckboxListTile));
    await tapAndSettle(tester, find.widgetWithText(FilledButton, 'Accept'));
    expect(api.profile.acceptedTerms, 4);
    expect(sent(api), hasLength(1));
  });

  testWidgets('starting an ad asks for the terms first', (tester) async {
    final api = FakeApi();
    api.profile
      ..termsVersion = 1
      ..advertiserType = 'owner'
      ..acceptedVersion = 1
      ..emailVerified = true;
    await pumpApp(
      tester,
      api: api,
      size: const Size(400, 1600),
      tokenStore: MemoryTokenStore(refreshToken: 'stored'),
    );
    await tapAndSettle(tester, find.text('Post').last);
    await tapAndSettle(tester, find.text('New ad'));
    expect(api.post.drafts, isEmpty);
    await tapAndSettle(tester, find.byType(CheckboxListTile));
    await tapAndSettle(tester, find.widgetWithText(FilledButton, 'Accept'));
    expect(api.post.drafts, hasLength(1));
  });

  test('calls made together are asked once, and a "Not now" holds for them all', () async {
    var now = DateTime.utc(2026, 12, 27);
    var shown = 0;
    final gate = TermsGate(now: () => now);
    expect(await gate.ask(), isFalse); // nothing to show the terms with
    gate.open = () => shown++;

    final calls = [gate.ask(), gate.ask(), gate.ask()];
    gate.answer(accepted: false);
    expect(await Future.wait(calls), [false, false, false]);
    expect(await gate.ask(), isFalse);
    expect(shown, 1);

    now = now.add(const Duration(seconds: 6));
    final later = gate.ask();
    gate.answer(accepted: true);
    expect(await later, isTrue);
    expect(shown, 2);
  });
}
