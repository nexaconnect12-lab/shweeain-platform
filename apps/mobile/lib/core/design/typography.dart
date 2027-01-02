import 'package:flutter/foundation.dart' show TargetPlatform, defaultTargetPlatform;
import 'package:material_ui/material_ui.dart';

/// Family name of the bundled Noto Sans Myanmar (OFL, ADR-0007).
const myanmarFontFamily = 'NotoSansMyanmar';

/// Family name of the bundled Inter (OFL), for Latin text on Android.
const interFontFamily = 'Inter';

/// The name by which iOS gives its own font.
const appleFontFamily = '.AppleSystemUIFont';

/// The fonts asked after a style's own. On iOS Apple's comes first: Flutter does not provide the family that Material
/// names for small text (`CupertinoSystemText`), and the Myanmar font has Latin letters too.
List<String> get fontFallback => [if (defaultTargetPlatform == TargetPlatform.iOS) appleFontFamily, myanmarFontFamily];

/// The family of every style: Inter on Android; null keeps the one that Material names, Apple's own font on iOS.
String? get latinFontFamily => defaultTargetPlatform == TargetPlatform.android ? interFontFamily : null;

/// Material 3 sizes, weights and line heights for Latin text.
final _geometry = Typography.material2021().englishLike;

/// Adds the Myanmar font to every style and sets the line heights of a script.
///
/// Latin text is Inter on Android, bundled, and San Francisco on iOS. Myanmar glyphs always come
/// from the bundled Myanmar font, so they render the same on every device.
/// The bundled fonts are variable, so each style sets its `wght` axis. Myanmar
/// stacks medials and tone marks above and below the base letter, so its lines
/// need more height than Latin ones (NFR-I18N-01). Sizes come from Material's
/// geometry, because a [ThemeData] only gets them inside [MaterialApp].
TextTheme scriptTextTheme(TextTheme base, {required bool myanmar}) {
  TextStyle? adjust(TextStyle? style, TextStyle? geometry) {
    if (style == null && geometry == null) {
      return null;
    }

    final merged = (geometry ?? const TextStyle()).merge(style);
    final weight = merged.fontWeight ?? FontWeight.w400;
    final size = merged.fontSize ?? 14;
    return merged.copyWith(
      fontFamilyFallback: fontFallback,
      fontVariations: [
        FontVariation.weight(weight.value.toDouble()),
        // Inter has narrower shapes for larger text, from 14 to 32.
        if (latinFontFamily == interFontFamily) FontVariation('opsz', size.clamp(14, 32).toDouble()),
      ],
      height: myanmar ? myanmarLineHeight(size) : geometry?.height,
      // Letters stand in the middle of their line, level with the icons beside them.
      leadingDistribution: TextLeadingDistribution.even,
    );
  }

  return TextTheme(
    displayLarge: adjust(base.displayLarge, _geometry.displayLarge),
    displayMedium: adjust(base.displayMedium, _geometry.displayMedium),
    displaySmall: adjust(base.displaySmall, _geometry.displaySmall),
    headlineLarge: adjust(base.headlineLarge, _geometry.headlineLarge),
    headlineMedium: adjust(base.headlineMedium, _geometry.headlineMedium),
    headlineSmall: adjust(base.headlineSmall, _geometry.headlineSmall),
    titleLarge: adjust(base.titleLarge, _geometry.titleLarge),
    titleMedium: adjust(base.titleMedium, _geometry.titleMedium),
    titleSmall: adjust(base.titleSmall, _geometry.titleSmall),
    bodyLarge: adjust(base.bodyLarge, _geometry.bodyLarge),
    bodyMedium: adjust(base.bodyMedium, _geometry.bodyMedium),
    bodySmall: adjust(base.bodySmall, _geometry.bodySmall),
    labelLarge: adjust(base.labelLarge, _geometry.labelLarge),
    labelMedium: adjust(base.labelMedium, _geometry.labelMedium),
    labelSmall: adjust(base.labelSmall, _geometry.labelSmall),
  );
}

/// [style] with [weight], keeping the variable font's `wght` axis in step.
/// Use this instead of `copyWith(fontWeight: ...)` on theme styles.
TextStyle withWeight(TextStyle style, FontWeight weight) => style.copyWith(
  fontWeight: weight,
  fontVariations: [
    FontVariation.weight(weight.value.toDouble()),
    ...?style.fontVariations?.where((v) => v.axis != 'wght'),
  ],
);

/// Line height (multiple of the font size) for Myanmar text of [fontSize].
double myanmarLineHeight(double fontSize) => switch (fontSize) {
  >= 28 => 1.45,
  >= 20 => 1.6,
  _ => 1.75,
};
