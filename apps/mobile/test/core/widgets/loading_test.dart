import 'dart:async';
import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shweeain_mobile/core/widgets/loading.dart';
import 'package:shweeain_mobile/l10n/generated/app_localizations.dart';

import '../../helpers/fake_api.dart';
import '../../helpers/test_app.dart';

/// Screen readers say that something is loading (NFR-ACC-01, K-179).
void main() {
  for (final (locale, text) in const [(Locale('en'), 'Loading'), (Locale('my'), 'ဖွင့်နေပါသည်')]) {
    testWidgets('is announced, and shows no word: ${locale.languageCode}', (tester) async {
      final handle = tester.ensureSemantics();
      await tester.pumpWidget(
        MaterialApp(
          locale: locale,
          supportedLocales: AppLocalizations.supportedLocales,
          localizationsDelegates: AppLocalizations.localizationsDelegates,
          home: const Scaffold(body: Loading()),
        ),
      );
      await tester.pump();
      final node = tester.getSemantics(find.bySemanticsLabel(text)).getSemanticsData();
      expect(node.flagsCollection.isLiveRegion, isTrue);
      expect(find.byType(CircularProgressIndicator), findsOneWidget);
      expect(find.text(text), findsNothing);
      handle.dispose();
    });
  }

  testWidgets('further results say that they load', (tester) async {
    final handle = tester.ensureSemantics();
    final api = FakeApi(listings: [for (var i = 0; i < 25; i++) syntheticItem(i)])..holdLaterPages = Completer<void>();
    await pumpApp(tester, api: api);
    await tester.scrollUntilVisible(
      find.byType(Loading),
      300,
      scrollable: find.descendant(of: find.byType(ListView).first, matching: find.byType(Scrollable)).first,
    );
    await tester.pump();
    expect(find.bySemanticsLabel('Loading'), findsOneWidget);
    api.holdLaterPages!.complete();
    await tester.pumpAndSettle();
    expect(find.bySemanticsLabel('Loading'), findsNothing);
    handle.dispose();
  });

  test('no page shows a silent wheel in its middle', () {
    final silent = [
      for (final file in Directory('lib/features').listSync(recursive: true).whereType<File>())
        if (file.path.endsWith('.dart') &&
            RegExp(r'Center\(\s*child: (const )?CircularProgressIndicator').hasMatch(file.readAsStringSync()))
          file.path,
    ];
    expect(silent, isEmpty, reason: 'Use Loading instead.');
  });
}
