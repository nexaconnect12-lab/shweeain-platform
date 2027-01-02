import 'package:flutter/rendering.dart';
import 'package:flutter_map/flutter_map.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shweeain_mobile/app/app.dart';
import 'package:shweeain_mobile/app/router.dart';
import 'package:shweeain_mobile/core/design/typography.dart';
import 'package:shweeain_mobile/core/widgets/fit_text.dart';

import '../helpers/fake_auth.dart';
import '../helpers/test_app.dart';
import 'screens.dart';

/// Accessibility of every screen (NFR-ACC-01): labels, tap targets, contrast and headings, and double text size on a
/// small phone.
void main() {
  const locales = [Locale('en'), Locale('my')];
  final names = screens(filledApi()).keys.toList();

  Future<void> open(
    WidgetTester tester,
    String name,
    Locale locale, {
    ThemeMode mode = ThemeMode.light,
    Size size = const Size(400, 2400),
    double textScale = 1,
  }) async {
    final api = filledApi();
    await pumpApp(
      tester,
      api: api,
      locale: locale,
      themeMode: mode,
      size: size,
      textScale: textScale,
      tokenStore: MemoryTokenStore(refreshToken: 'stored'),
    );
    ProviderScope.containerOf(tester.element(find.byType(ShweEainApp))).read(routerProvider).go(screens(api)[name]!);
    await tester.pumpAndSettle();
  }

  int headers(WidgetTester tester) {
    var count = 0;
    bool visit(SemanticsNode node) {
      if (node.getSemanticsData().flagsCollection.isHeader) {
        count++;
      }
      node.visitChildren(visit);
      return true;
    }

    visit(tester.binding.renderViews.first.owner!.semanticsOwner!.rootSemanticsNode!);
    return count;
  }

  group('labels, tap targets, contrast and headings', () {
    for (final name in names) {
      for (final locale in locales) {
        for (final mode in const [ThemeMode.light, ThemeMode.dark]) {
          testWidgets('$name: ${locale.languageCode} ${mode.name}', (tester) async {
            final handle = tester.ensureSemantics();
            await open(tester, name, locale, mode: mode);
            await expectLater(tester, meetsGuideline(androidTapTargetGuideline));
            await expectLater(tester, meetsGuideline(iOSTapTargetGuideline));
            await expectLater(tester, meetsGuideline(labeledTapTargetGuideline));
            await expectLater(tester, meetsGuideline(textContrastGuideline));
            expect(headers(tester), isPositive, reason: 'A screen needs a title or heading to jump to.');
            handle.dispose();
          });
        }
      }
    }
  });

  group('the words of tabs are whole up to the largest text of an iPhone', () {
    setUpAll(loadAppFonts);

    for (final name in ['place', 'saved']) {
      for (final locale in locales) {
        testWidgets('$name: ${locale.languageCode}', (tester) async {
          for (final scale in [1.0, 2.0, 3.12]) {
            await open(tester, name, locale, size: const Size(393, 852), textScale: scale);
            expect(tester.takeException(), isNull);
            final words = find.descendant(of: find.byType(Tab), matching: find.byType(RichText));
            expect(words, findsAtLeast(2));
            for (final word in tester.renderObjectList<RenderParagraph>(words)) {
              final reason = '${word.text.toPlainText()} at $scale';
              expect(
                word.size.height,
                greaterThanOrEqualTo(word.getMaxIntrinsicHeight(double.infinity)),
                reason: reason,
              );
              expect(word.size.width, greaterThanOrEqualTo(word.getMaxIntrinsicWidth(double.infinity)), reason: reason);
            }
            await tester.pumpWidget(const SizedBox());
          }
        });
      }
    }
  });

  for (final (name, text) in [('home', 'Synthetic room 1'), ('requests', 'Harbour Town'), ('my ads', 'Live room')]) {
    testWidgets('$name: a card says that it is a button', (tester) async {
      final handle = tester.ensureSemantics();
      await open(tester, name, const Locale('en'));
      final card = tester.getSemantics(find.textContaining(text).first).getSemanticsData();
      expect(card.flagsCollection.isButton, isTrue);
      expect(card.hasAction(SemanticsAction.tap), isTrue);
      handle.dispose();
    });
  }

  group('text on a small phone, at normal and double size', () {
    // The real fonts: the test font is much wider. Contrast is checked above without them (their smooth edges mislead
    // the contrast guideline).
    setUpAll(loadAppFonts);

    // Texts written by people may be shortened in lists and app bars; opening the item shows them in full.
    final written = RegExp('Quiet nurse|Synthetic room|Live room|Old room|Common room near|ဆင်သက်တစ် အခန်း|ဘိရှန်အနီး');

    List<String> cutTexts(WidgetTester tester) => [
      for (final p in tester.allRenderObjects.whereType<RenderParagraph>())
        if (p.attached && !p.debugNeedsLayout && p.didExceedMaxLines && !written.hasMatch(p.text.toPlainText()))
          p.text.toPlainText(),
    ];

    /// Texts that [FitText] had to make smaller than 12 logical pixels.
    List<String> tinyTexts(WidgetTester tester) => [
      for (final element in find.byType(FitText).evaluate())
        if (find.descendant(of: find.byElementPredicate((e) => e == element), matching: find.byType(RichText))
            case final text)
          if (tester.renderObject<RenderParagraph>(text.first) case final p)
            if (p.textScaler.scale(p.text.style!.fontSize!) * p.getTransformTo(element.renderObject).entry(0, 0) < 12)
              p.text.toPlainText(),
    ];

    /// Texts in another font than the theme's, or whose weight the variable font would not follow.
    List<String> otherFonts(WidgetTester tester) => [
      for (final p in tester.allRenderObjects.whereType<RenderParagraph>())
        if (p.attached && p.text.style?.fontFamily != 'MaterialIcons' && p.text.toPlainText().trim().isNotEmpty)
          if (p.text.style case final style)
            if (style?.fontFamily != interFontFamily ||
                style?.fontFamilyFallback?.last != myanmarFontFamily ||
                style?.fontVariations?.first.value != (style?.fontWeight ?? FontWeight.w400).value)
              '${p.text.toPlainText()} ${style?.fontFamily} ${style?.fontVariations}',
    ];

    /// Words of the tab names below that stand on two lines.
    List<String> brokenTabNames(WidgetTester tester) => [
      for (final p in tester.renderObjectList<RenderParagraph>(
        find.descendant(of: find.byType(NavigationBar), matching: find.byType(RichText)),
      ))
        for (final word in RegExp(r'\S+').allMatches(p.text.toPlainText()))
          if (p
                  .getBoxesForSelection(TextSelection(baseOffset: word.start, extentOffset: word.end))
                  .map((box) => box.top.round())
                  .toSet()
                  .length >
              1)
            word[0]!,
    ];

    void check(WidgetTester tester) {
      expect(brokenTabNames(tester), isEmpty);
      expect(otherFonts(tester), isEmpty);
      expect(tester.takeException(), isNull);
      expect(cutTexts(tester), isEmpty, reason: 'Cut off.');
      expect(tinyTexts(tester), isEmpty, reason: 'Too small to read.');
    }

    for (final name in names) {
      for (final (locale, scale) in [
        for (final l in locales) ...[(l, 1.0), (l, 2.0)],
      ]) {
        testWidgets('$name: ${locale.languageCode} ${scale.toInt()}x', (tester) async {
          await open(tester, name, locale, size: const Size(320, 640), textScale: scale);
          check(tester);
          // On a map the map is what people look at, not the note below it.
          if (find.byType(FlutterMap).evaluate().isNotEmpty && name == 'results map') {
            expect(tester.getSize(find.byType(FlutterMap)).height, greaterThanOrEqualTo(640 * 0.4));
            return;
          }

          final scrollables = find.byWidgetPredicate(
            (w) => w is Scrollable && axisDirectionToAxis(w.axisDirection) == Axis.vertical,
          );
          if (scrollables.evaluate().isEmpty) {
            return;
          }
          final tallest = scrollables
              .evaluate()
              .map((e) => (e.renderObject! as RenderBox).size.height)
              .reduce((a, b) => a > b ? a : b);
          expect(tallest, greaterThanOrEqualTo(256), reason: 'Fixed bars leave less than 40% of the screen to read.');

          for (var i = 0; i < 12; i++) {
            await tester.drag(scrollables.last, const Offset(0, -350), warnIfMissed: false);
            await tester.pumpAndSettle();
            check(tester);
          }
        });
      }
    }

    testWidgets('the contact button of a room is reachable and opens the contact sheet (K-146)', (tester) async {
      const my = Locale('my');
      final l10n = await stringsFor(my);
      await open(tester, 'listing', my, size: const Size(320, 640), textScale: 2);
      await tester.scrollUntilVisible(find.text(l10n.detailContact), 100, scrollable: find.byType(Scrollable).first);
      await tester.pumpAndSettle();
      await tester.tap(find.text(l10n.detailContact));
      await tester.pumpAndSettle();
      expect(tester.takeException(), isNull);
      expect(find.byType(BottomSheet), findsOneWidget);
      expect(cutTexts(tester), isEmpty);
    });
  });

  testWidgets('screen readers hear who wrote each message', (tester) async {
    final handle = tester.ensureSemantics();
    await open(tester, 'conversation', const Locale('en'));
    // Who, what and when in one stop; the newest one is said when it arrives.
    final mine = tester.getSemantics(find.bySemanticsLabel('You: Hello')).getSemanticsData();
    expect(mine.value, endsWith('Seen'));
    expect(mine.flagsCollection.isLiveRegion, isFalse);
    final theirs = tester.getSemantics(find.bySemanticsLabel('The other person: Hi')).getSemanticsData();
    expect(theirs.value, contains('2026'));
    expect(theirs.flagsCollection.isLiveRegion, isTrue);
    handle.dispose();
  });

  testWidgets('unread numbers are heard once, with what they count', (tester) async {
    final handle = tester.ensureSemantics();
    await open(tester, 'messages', const Locale('en'));
    Iterable<String> heard() => tester.semantics.simulatedAccessibilityTraversal().map((n) => n.label);
    expect(heard().where((l) => l.startsWith('1 unread message\n')), hasLength(2), reason: 'the row and the tab');
    await open(tester, 'home', const Locale('en'));
    expect(heard().where((l) => l.split('\n').contains('1')), isEmpty);
    handle.dispose();
  });
}
