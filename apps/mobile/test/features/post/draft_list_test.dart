import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shweeain_mobile/features/post/ui/wizard_widgets.dart';

import '../../helpers/fake_api.dart';
import '../../helpers/fake_auth.dart';
import '../../helpers/test_app.dart';

const _id = '00000000-0000-7000-8000-0000000000e1';

/// The draft list shows what the wizard saved, however the wizard is left (K-194).
void main() {
  Future<FakeApi> openText(WidgetTester tester) async {
    final api = FakeApi();
    api.profile
      ..advertiserType = 'owner'
      ..acceptedVersion = 1;
    api.post.drafts[_id] = {
      'id': _id,
      'version': 1,
      'data': {
        'countryCode': 'SG',
        'text': {'titleEn': 'Old title'},
        'step': 7,
      },
      'unit': null,
    };
    await pumpApp(
      tester,
      api: api,
      size: const Size(400, 2000),
      tokenStore: MemoryTokenStore(refreshToken: 'stored'),
    );
    await tester.tap(find.text('Post').last);
    await tester.pumpAndSettle();
    await tester.tap(find.text('Old title'));
    await tester.pumpAndSettle();
    return api;
  }

  Future<void> type(WidgetTester tester, String title) => tester.enterText(
    find.descendant(of: find.widgetWithText(Question, 'Title in English'), matching: find.byType(TextField)),
    title,
  );

  Future<void> postTab(WidgetTester tester) async {
    await tester.tap(find.descendant(of: find.byType(NavigationBar), matching: find.text('Post')));
    await tester.pumpAndSettle();
  }

  Object? savedTitle(FakeApi api) => ((api.post.drafts[_id]!['data']! as Map)['text'] as Map)['titleEn'];

  testWidgets('left with the tab button after the save', (tester) async {
    await openText(tester);
    await type(tester, 'New title');
    await tester.pump(const Duration(seconds: 1));
    await tester.pumpAndSettle();
    await postTab(tester);
    expect(find.text('Your drafts'), findsOneWidget);
    expect(find.text('New title'), findsOneWidget);
    expect(find.text('Old title'), findsNothing);
  });

  testWidgets('left before the save: what was typed is saved and shown', (tester) async {
    final api = await openText(tester);
    await type(tester, 'New title');
    await tester.pump();
    await postTab(tester);
    await tester.pump(const Duration(seconds: 1));
    await tester.pumpAndSettle();
    expect(savedTitle(api), 'New title');
    expect(find.text('New title'), findsOneWidget);
    expect(api.requests.where((r) => r.method == 'PUT').map((r) => (jsonDecode(r.body) as Map)['version']), [1]);
  });

  testWidgets('a draft changed on another device shows when the tab is shown again', (tester) async {
    final api = await openText(tester);
    await postTab(tester);
    await tester.tap(find.descendant(of: find.byType(NavigationBar), matching: find.text('Search')));
    await tester.pumpAndSettle();
    ((api.post.drafts[_id]!['data']! as Map)['text'] as Map)['titleEn'] = 'Other device';
    await postTab(tester);
    expect(find.text('Other device'), findsOneWidget);
  });

  testWidgets('without a connection the list stays, and nothing keeps trying in the background', (tester) async {
    final api = await openText(tester);
    api.offline = true;
    await type(tester, 'New title');
    await tester.pump();
    await postTab(tester);
    await tester.pump(const Duration(seconds: 1));
    await tester.pumpAndSettle();
    expect(find.text('Old title'), findsOneWidget);
    final before = api.requests.length;
    await tester.pump(const Duration(minutes: 1));
    expect(api.requests, hasLength(before));
  });
}
