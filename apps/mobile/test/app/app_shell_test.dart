import 'package:cupertino_ui/cupertino_ui.dart' show CupertinoAlertDialog, CupertinoPageTransitionsBuilder;
import 'package:flutter/foundation.dart' show debugDefaultTargetPlatformOverride;
import 'package:flutter/rendering.dart' show RenderParagraph;
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shweeain_mobile/core/design/typography.dart';
import 'package:shweeain_mobile/core/routing/app_routes.dart';
import 'package:shweeain_mobile/features/gallery/gallery_page.dart';
import 'package:shweeain_mobile/features/search/ui/home_page.dart';
import 'package:shweeain_mobile/features/shell/not_found_page.dart';

import '../helpers/test_app.dart';

const _en = Locale('en');
const _my = Locale('my');

/// Taps a tab of the bottom bar by its label.
Future<void> _tapTab(WidgetTester tester, String label) async {
  await tester.tap(find.descendant(of: find.byType(NavigationBar), matching: find.text(label)));
  await tester.pumpAndSettle();
}

Future<void> _openGallery(WidgetTester tester, Locale locale) async {
  final l10n = await stringsFor(locale);
  await _tapTab(tester, l10n.tabAccount);
  await tester.tap(find.text(l10n.galleryTitle));
  await tester.pumpAndSettle();
}

void main() {
  testWidgets('the app opens on the home page of Search with five tabs', (tester) async {
    await pumpApp(tester, start: AppRoutes.search);
    expect(find.byType(HomePage), findsOneWidget);
    expect(find.byType(NavigationDestination), findsNWidgets(5));
    expect(find.text('Find a room'), findsOneWidget);
    expect(find.textContaining('No rooms yet'), findsOneWidget);
    expect(tester.widget<NavigationBar>(find.byType(NavigationBar)).selectedIndex, 0);
  });

  testWidgets('each tab shows its own screen', (tester) async {
    await pumpApp(tester);
    for (final (tab, title) in [
      ('Saved', 'Saved'),
      ('Post', 'Post an ad'),
      ('Messages', 'Messages'),
      ('Account', 'Account'),
      ('Search', 'Find a room'),
    ]) {
      await _tapTab(tester, tab);
      expect(
        find.descendant(of: find.byType(AppBar), matching: find.text(title)),
        findsOneWidget,
        reason: tab,
      );
    }
  });

  testWidgets('choosing Myanmar switches every label and the Myanmar line height', (tester) async {
    await pumpApp(tester, locale: null);
    await _tapTab(tester, 'Account');
    await tester.tap(find.text('မြန်မာ'));
    await tester.pumpAndSettle();

    final my = await stringsFor(_my);
    for (final label in [my.tabSearch, my.tabSaved, my.tabPost, my.tabMessages, my.tabAccount]) {
      expect(find.descendant(of: find.byType(NavigationBar), matching: find.text(label)), findsOneWidget);
    }
    expect(find.text(my.languageTitle), findsOneWidget);
    expect(Theme.of(tester.element(find.text(my.languageTitle))).textTheme.bodyMedium!.height, 1.75);

    await tester.tap(find.text(my.languageEnglish));
    await tester.pumpAndSettle();
    expect(find.text('Language'), findsOneWidget);
  });

  testWidgets('choosing Dark switches the theme and the choice is marked', (tester) async {
    await pumpApp(tester);
    await _tapTab(tester, 'Account');
    await tester.tap(find.text('Dark'));
    await tester.pumpAndSettle();
    expect(Theme.of(tester.element(find.text('Dark'))).brightness, Brightness.dark);
    final dark = tester.widget<ListTile>(find.widgetWithText(ListTile, 'Dark'));
    expect(dark.selected, isTrue);
    expect(
      tester.getSemantics(find.widgetWithText(ListTile, 'Dark')),
      isSemantics(label: 'Dark', isChecked: true, isInMutuallyExclusiveGroup: true),
    );
    expect(
      tester.getSemantics(find.widgetWithText(ListTile, 'Light')),
      isSemantics(label: 'Light', isChecked: false, isInMutuallyExclusiveGroup: true),
    );
  });

  testWidgets('the gallery opens from Account and a second tap on the tab returns', (tester) async {
    await pumpApp(tester);
    await _openGallery(tester, _en);
    expect(find.byType(GalleryPage), findsOneWidget);
    await _tapTab(tester, 'Account');
    expect(find.byType(GalleryPage), findsNothing);
    expect(find.text('Language'), findsOneWidget);
  });

  testWidgets('each tab keeps its place when switching tabs', (tester) async {
    await pumpApp(tester);
    await _openGallery(tester, _en);
    await _tapTab(tester, 'Search');
    await _tapTab(tester, 'Account');
    expect(find.byType(GalleryPage), findsOneWidget);
  });

  testWidgets('the root location opens Search', (tester) async {
    await pumpApp(tester);
    GoRouter.of(tester.element(find.byType(NavigationBar))).go('/');
    await tester.pumpAndSettle();
    expect(find.text('Find a room'), findsOneWidget);
  });

  testWidgets('an unknown link shows "not found" without the link and leads back to search', (tester) async {
    await pumpApp(tester);
    GoRouter.of(tester.element(find.byType(NavigationBar))).go('/oauthredirect?code=SECRET123&state=abc');
    await tester.pumpAndSettle();
    expect(find.byType(NotFoundPage), findsOneWidget);
    expect(find.textContaining('SECRET123'), findsNothing);
    expect(find.textContaining('oauthredirect'), findsNothing);
    await tester.tap(find.text('Go to search'));
    await tester.pumpAndSettle();
    expect(find.text('Find a room'), findsOneWidget);
  });

  group('Accessibility (NFR-ACC-01)', () {
    for (final locale in [_en, _my]) {
      for (final mode in [ThemeMode.light, ThemeMode.dark]) {
        testWidgets('touch targets, labels and contrast: $locale ${mode.name}', (tester) async {
          final handle = tester.ensureSemantics();
          try {
            await pumpApp(tester, locale: locale, themeMode: mode, size: const Size(400, 5000));
            final l10n = await stringsFor(locale);
            for (final tab in [l10n.tabSearch, l10n.tabAccount]) {
              await _tapTab(tester, tab);
              await expectLater(tester, meetsGuideline(androidTapTargetGuideline));
              await expectLater(tester, meetsGuideline(iOSTapTargetGuideline));
              await expectLater(tester, meetsGuideline(labeledTapTargetGuideline));
              await expectLater(tester, meetsGuideline(textContrastGuideline));
            }

            await _openGallery(tester, locale);
            await expectLater(tester, meetsGuideline(androidTapTargetGuideline));
            await expectLater(tester, meetsGuideline(labeledTapTargetGuideline));
            await expectLater(tester, meetsGuideline(textContrastGuideline));
          } finally {
            handle.dispose();
          }
        });
      }
    }

    for (final locale in [_en, _my]) {
      testWidgets('double text size never overflows: $locale', (tester) async {
        await pumpApp(tester, locale: locale, size: const Size(360, 16000), textScale: 2);
        final l10n = await stringsFor(locale);
        for (final tab in [l10n.tabSaved, l10n.tabPost, l10n.tabMessages, l10n.tabAccount, l10n.tabSearch]) {
          await _tapTab(tester, tab);
          expect(tester.takeException(), isNull, reason: tab);
        }

        // No tab label is cut off or shortened with an ellipsis.
        final labels = find.descendant(of: find.byType(NavigationBar), matching: find.byType(RichText));
        for (final element in labels.evaluate()) {
          expect((element.renderObject! as RenderParagraph).didExceedMaxLines, isFalse);
        }

        await _openGallery(tester, locale);
        expect(tester.takeException(), isNull);
        expect(find.text(l10n.galleryAdaptive), findsOneWidget);
      });
    }
  });

  group('iOS touches', () {
    testWidgets('iOS uses iOS page transitions, switch and dialog', (tester) async {
      debugDefaultTargetPlatformOverride = TargetPlatform.iOS;
      try {
        await pumpApp(tester, size: const Size(400, 5000));
        final theme = Theme.of(tester.element(find.byType(NavigationBar)));
        expect(theme.platform, TargetPlatform.iOS);
        expect(theme.pageTransitionsTheme.builders[TargetPlatform.iOS], isA<CupertinoPageTransitionsBuilder>());

        await _openGallery(tester, _en);
        // Switch.adaptive draws the iOS switch itself on iOS.
        expect(Theme.of(tester.element(find.byType(Switch))).platform, TargetPlatform.iOS);
        await tester.tap(find.text('Show dialog'));
        await tester.pumpAndSettle();
        expect(find.byType(CupertinoAlertDialog), findsOneWidget);
        await tester.tap(find.descendant(of: find.byType(CupertinoAlertDialog), matching: find.text('Cancel')));
        await tester.pumpAndSettle();
        expect(find.byType(CupertinoAlertDialog), findsNothing);
        expect(find.byType(GalleryPage), findsOneWidget, reason: 'closing the dialog keeps the page');
      } finally {
        debugDefaultTargetPlatformOverride = null;
      }
    });

    testWidgets('the iOS dialog keeps the Myanmar font, line height and letter spacing', (tester) async {
      debugDefaultTargetPlatformOverride = TargetPlatform.iOS;
      try {
        final my = await stringsFor(_my);
        await pumpApp(tester, locale: _my, size: const Size(400, 5000));
        await _openGallery(tester, _my);
        await tester.scrollUntilVisible(
          find.text(my.sampleDialogButton),
          400,
          scrollable: find.descendant(of: find.byType(GalleryPage), matching: find.byType(Scrollable)).first,
        );
        await tester.pumpAndSettle();
        await tester.tap(find.text(my.sampleDialogButton));
        await tester.pumpAndSettle();
        for (final text in [my.sampleDialogTitle, my.sampleDialogMessage, my.dialogCancel, my.dialogRemove]) {
          final style = tester
              .widget<Text>(find.descendant(of: find.byType(CupertinoAlertDialog), matching: find.text(text)))
              .style!;
          expect(style.inherit, isFalse, reason: text);
          expect(style.fontFamilyFallback, [appleFontFamily, myanmarFontFamily], reason: text);
          expect(style.height, greaterThanOrEqualTo(1.6), reason: text);
          expect(style.letterSpacing, 0, reason: text);
        }
      } finally {
        debugDefaultTargetPlatformOverride = null;
      }
    });

    testWidgets('Android keeps Material controls', (tester) async {
      await pumpApp(tester, size: const Size(400, 5000));
      await _openGallery(tester, _en);
      await tester.tap(find.text('Show dialog'));
      await tester.pumpAndSettle();
      expect(find.byWidgetPredicate((widget) => widget is AlertDialog), findsOneWidget);
      // Buttons, fields, chips and the dialog itself all have the font of the theme.
      for (final text in tester.renderObjectList<RenderParagraph>(find.byType(RichText))) {
        final family = text.text.style?.fontFamily;
        expect(family, anyOf(interFontFamily, 'MaterialIcons'), reason: text.text.toPlainText());
      }

      await tester.tap(find.widgetWithText(TextButton, 'Remove'));
      await tester.pumpAndSettle();
      expect(find.byWidgetPredicate((widget) => widget is AlertDialog), findsNothing);
      expect(find.byType(GalleryPage), findsOneWidget, reason: 'closing the dialog keeps the page');
      expect(find.byType(CupertinoAlertDialog), findsNothing);
    });
  });
}
