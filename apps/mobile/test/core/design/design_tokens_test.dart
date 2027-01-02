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
        expect(style.fontVariations, [
          FontVariation.weight((style.fontWeight ?? FontWeight.w400).value.toDouble()),
          // Inter's shapes for the size of the text.
          FontVariation('opsz', style.fontSize!.clamp(14, 32).toDouble()),
        ]);
        expect(withWeight(style, FontWeight.w700).fontVariations, [
          const FontVariation.weight(700),
          style.fontVariations!.last,
        ]);
      }
    });

    test('on iOS every style asks for the font of Apple before the Myanmar one', () {
      debugDefaultTargetPlatformOverride = TargetPlatform.iOS;
      addTearDown(() => debugDefaultTargetPlatformOverride = null);
      for (final locale in const [Locale('en'), Locale('my')]) {
        for (final style in all(AppTheme.forLocale(AppTheme.light(), locale).textTheme)) {
          expect(style.fontFamilyFallback, [appleFontFamily, myanmarFontFamily]);
          expect(style.fontVariations, [FontVariation.weight((style.fontWeight ?? FontWeight.w400).value.toDouble())]);
        }
      }
    });

    for (final platform in [TargetPlatform.android, TargetPlatform.iOS]) {
      test('every style of the theme has the Latin font of ${platform.name}', () {
        debugDefaultTargetPlatformOverride = platform;
        addTearDown(() => debugDefaultTargetPlatformOverride = null);
        // What Material alone gives: on iOS nothing of it may change.
        final material = ThemeData(useMaterial3: true);
        for (final (theme, locale) in [
          for (final t in [AppTheme.light(), AppTheme.dark()])
            for (final l in const [Locale('en'), Locale('my')]) (AppTheme.forLocale(t, l), l),
        ]) {
          for (final (ours, plain) in [
            (theme.textTheme, material.textTheme),
            (theme.primaryTextTheme, material.primaryTextTheme),
          ]) {
            for (final (style, original) in [for (var i = 0; i < 9; i++) (all(ours)[i], all(plain)[i])]) {
              final family = platform == TargetPlatform.android ? interFontFamily : original.fontFamily;
              expect(style.fontFamily, family, reason: '$locale ${style.fontSize}');
              expect(style.fontFamilyFallback!.last, myanmarFontFamily);
            }
          }
        }
      });
    }

    test('Inter has no Myanmar letters, so they come from Noto; its weights are really different', () {
      double width(String text, TextStyle style) {
        final painter = TextPainter(
          text: TextSpan(text: text, style: style),
          textDirection: TextDirection.ltr,
        )..layout();
        addTearDown(painter.dispose);
        return painter.width;
      }

      const noto = TextStyle(fontFamily: myanmarFontFamily, fontSize: 16);
      const inter = TextStyle(fontFamily: interFontFamily, fontFamilyFallback: [myanmarFontFamily], fontSize: 16);
      for (final weight in [FontWeight.w400, FontWeight.w500, FontWeight.w700]) {
        expect(width('အခန်းငှားမည်', withWeight(inter, weight)), width('အခန်းငှားမည်', withWeight(noto, weight)));
      }
      final widths = [
        for (final weight in [FontWeight.w400, FontWeight.w500, FontWeight.w600, FontWeight.w700])
          width('Common room near Bishan', withWeight(inter, weight)),
      ];
      for (var i = 1; i < widths.length; i++) {
        expect(widths[i], greaterThan(widths[i - 1] + 0.5), reason: '$widths');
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
        // Inter's capitals are 0.7275 of the font size high (1490 of 2048 units in the file).
        final middle = baseline - 0.7275 * style.fontSize! / 2;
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
