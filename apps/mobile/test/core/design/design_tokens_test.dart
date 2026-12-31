import 'dart:convert';

import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shweeain_mobile/core/design/contrast.dart';
import 'package:shweeain_mobile/core/design/theme.dart';
import 'package:shweeain_mobile/core/design/tokens.dart';
import 'package:shweeain_mobile/core/design/typography.dart';

import '../../helpers/test_app.dart';

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();

  group('Contrast (WCAG 2.2 AA, NFR-ACC-01)', () {
    for (final (name, scheme, app) in [
      ('light', lightColorScheme, AppColors.light),
      ('dark', darkColorScheme, AppColors.dark),
    ]) {
      final textPairs = {
        'onPrimary on primary': (scheme.onPrimary, scheme.primary),
        'onPrimaryContainer on primaryContainer': (scheme.onPrimaryContainer, scheme.primaryContainer),
        'onSecondaryContainer on secondaryContainer': (scheme.onSecondaryContainer, scheme.secondaryContainer),
        'onTertiaryContainer on tertiaryContainer': (scheme.onTertiaryContainer, scheme.tertiaryContainer),
        'onError on error': (scheme.onError, scheme.error),
        'onErrorContainer on errorContainer': (scheme.onErrorContainer, scheme.errorContainer),
        'onSurface on surface': (scheme.onSurface, scheme.surface),
        'onSurfaceVariant on surface': (scheme.onSurfaceVariant, scheme.surface),
        'onSurfaceVariant on surfaceContainerHighest': (scheme.onSurfaceVariant, scheme.surfaceContainerHighest),
        'primary (links, prices) on surface': (scheme.primary, scheme.surface),
        'primary on surfaceContainerLow (cards)': (scheme.primary, scheme.surfaceContainerLow),
        'onSurfaceVariant on surfaceContainerLow (facts in cards)': (
          scheme.onSurfaceVariant,
          scheme.surfaceContainerLow,
        ),
        'error text on surface': (scheme.error, scheme.surface),
        'onInverseSurface on inverseSurface': (scheme.onInverseSurface, scheme.inverseSurface),
        'badge text on badge': (app.onSuccessContainer, app.successContainer),
      };

      for (final MapEntry(key: pair, value: (fg, bg)) in textPairs.entries) {
        test('$name: $pair reaches 4.5:1', () => expect(contrastRatio(fg, bg), greaterThanOrEqualTo(wcagAaText)));
      }

      test('$name: input borders reach 3:1 on surface', () {
        expect(contrastRatio(scheme.outline, scheme.surface), greaterThanOrEqualTo(wcagAaNonText));
      });
    }

    test('dark text on the brand gold reaches 4.5:1 (gold is never used as text)', () {
      expect(contrastRatio(AppColors.light.onBrandGold, BrandColors.gold), greaterThanOrEqualTo(wcagAaText));
    });

    test('the ratio is symmetric and spans 1 to 21', () {
      expect(contrastRatio(Colors.black, Colors.white), closeTo(21, 0.01));
      expect(contrastRatio(Colors.white, Colors.black), closeTo(21, 0.01));
      expect(contrastRatio(BrandColors.teal, BrandColors.teal), 1);
    });
  });

  group('Typography', () {
    setUpAll(loadAppFonts);

    final english = AppTheme.light().textTheme;
    final myanmar = AppTheme.forLocale(AppTheme.light(), const Locale('my')).textTheme;

    List<TextStyle> all(TextTheme t) => [
      t.displayLarge!,
      t.headlineSmall!,
      t.titleLarge!,
      t.titleMedium!,
      t.bodyLarge!,
      t.bodyMedium!,
      t.bodySmall!,
      t.labelLarge!,
      t.labelSmall!,
    ];

    test('every style falls back to the bundled Myanmar font and sets its weight axis', () {
      for (final style in [...all(english), ...all(myanmar)]) {
        expect(style.fontFamilyFallback, [myanmarFontFamily]);
        expect(style.fontVariations, [FontVariation.weight((style.fontWeight ?? FontWeight.w400).value.toDouble())]);
      }
    });

    test('on iOS every style asks for the font of Apple before the Myanmar one', () {
      debugDefaultTargetPlatformOverride = TargetPlatform.iOS;
      addTearDown(() => debugDefaultTargetPlatformOverride = null);
      for (final locale in const [Locale('en'), Locale('my')]) {
        for (final style in all(AppTheme.forLocale(AppTheme.light(), locale).textTheme)) {
          expect(style.fontFamilyFallback, [appleFontFamily, myanmarFontFamily]);
        }
      }
    });

    test('Myanmar lines are taller than English ones', () {
      expect(myanmar.bodyMedium!.height, 1.75);
      expect(myanmar.titleLarge!.height, 1.6);
      expect(myanmar.displayLarge!.height, 1.45);
      for (final (en, my) in [for (var i = 0; i < all(english).length; i++) (all(english)[i], all(myanmar)[i])]) {
        expect(my.height, greaterThan(en.height ?? 1.0));
        expect(my.fontSize, en.fontSize);
      }
    });

    test('switching back to English restores the original heights', () {
      final roundTrip = AppTheme.forLocale(
        AppTheme.forLocale(AppTheme.light(), const Locale('my')),
        const Locale('en'),
      );
      expect(roundTrip.textTheme.bodyMedium!.height, AppTheme.light().textTheme.bodyMedium!.height);
      expect(roundTrip.textTheme.bodyMedium!.leadingDistribution, TextLeadingDistribution.even);
    });

    test('the font of Latin text on Android is in the app, and letters stand in the middle of their line', () async {
      final families = (json.decode(await rootBundle.loadString('FontManifest.json')) as List<dynamic>)
          .cast<Map<String, dynamic>>();
      expect(families.map((f) => f['family']), contains(english.bodyMedium!.fontFamily));
      for (final style in all(english)) {
        final painter = TextPainter(
          text: TextSpan(text: 'NE9', style: style),
          textDirection: TextDirection.ltr,
        )..layout();
        addTearDown(painter.dispose);
        final baseline = painter.computeDistanceToActualBaseline(TextBaseline.alphabetic);
        // Roboto's capitals are 0.711 of the font size high.
        final middle = baseline - 0.711 * style.fontSize! / 2;
        expect(middle, closeTo(painter.height / 2, 0.06 * style.fontSize!), reason: '${style.fontSize}');
      }
    });

    test('touch targets are at least 48 dp', () {
      final theme = AppTheme.light();
      expect(theme.materialTapTargetSize, MaterialTapTargetSize.padded);
      expect(
        theme.filledButtonTheme.style!.minimumSize!.resolve({})!.height,
        greaterThanOrEqualTo(Sizes.minTouchTarget),
      );
      expect(Sizes.minTouchTarget, greaterThanOrEqualTo(44));
    });
  });
}
