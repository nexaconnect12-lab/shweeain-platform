import 'package:cupertino_ui/cupertino_ui.dart' show CupertinoPageTransitionsBuilder;
import 'package:material_ui/material_ui.dart';

import 'tokens.dart';
import 'typography.dart';

/// Light and dark themes built from the design tokens.
///
/// One Material 3 design for both platforms, with iOS touches on iOS
/// (owner decision, Phase 04): iOS page transitions and back swipe, and
/// platform scrolling, which Flutter applies per platform.
abstract final class AppTheme {
  static ThemeData light() => _build(lightColorScheme, AppColors.light);

  static ThemeData dark() => _build(darkColorScheme, AppColors.dark);

  /// [theme] with the line heights of [locale]'s script.
  static ThemeData forLocale(ThemeData theme, Locale locale) {
    final myanmar = locale.languageCode == 'my';
    return theme.copyWith(
      textTheme: scriptTextTheme(theme.textTheme, myanmar: myanmar),
      primaryTextTheme: scriptTextTheme(theme.primaryTextTheme, myanmar: myanmar),
    );
  }

  static ThemeData _build(ColorScheme scheme, AppColors colors) {
    final base = ThemeData(
      useMaterial3: true,
      colorScheme: scheme,
      fontFamily: latinFontFamily,
      materialTapTargetSize: MaterialTapTargetSize.padded,
      visualDensity: VisualDensity.standard,
    );
    final shape = RoundedRectangleBorder(borderRadius: BorderRadius.circular(Radii.m));
    const minimumSize = Size(64, Sizes.minTouchTarget);

    return base.copyWith(
      textTheme: scriptTextTheme(base.textTheme, myanmar: false),
      primaryTextTheme: scriptTextTheme(base.primaryTextTheme, myanmar: false),
      extensions: [colors],
      pageTransitionsTheme: const PageTransitionsTheme(
        builders: {
          TargetPlatform.android: FadeForwardsPageTransitionsBuilder(),
          TargetPlatform.iOS: CupertinoPageTransitionsBuilder(),
        },
      ),
      appBarTheme: const AppBarThemeData(centerTitle: false, scrolledUnderElevation: 2),
      filledButtonTheme: FilledButtonThemeData(
        style: FilledButton.styleFrom(minimumSize: minimumSize, shape: shape),
      ),
      outlinedButtonTheme: OutlinedButtonThemeData(
        style: OutlinedButton.styleFrom(minimumSize: minimumSize, shape: shape),
      ),
      textButtonTheme: TextButtonThemeData(
        style: TextButton.styleFrom(minimumSize: minimumSize, shape: shape),
      ),
      inputDecorationTheme: InputDecorationThemeData(
        border: OutlineInputBorder(borderRadius: BorderRadius.circular(Radii.m)),
        // Room for wrapped Myanmar helper and error text.
        helperMaxLines: 3,
        errorMaxLines: 3,
      ),
      cardTheme: CardThemeData(
        elevation: 0,
        color: scheme.surfaceContainerLow,
        margin: EdgeInsets.zero,
        shape: RoundedRectangleBorder(
          borderRadius: BorderRadius.circular(Radii.l),
          side: BorderSide(color: scheme.outlineVariant),
        ),
      ),
      chipTheme: ChipThemeData(shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(Radii.s))),
      navigationBarTheme: const NavigationBarThemeData(labelBehavior: NavigationDestinationLabelBehavior.alwaysShow),
      listTileTheme: const ListTileThemeData(minTileHeight: Sizes.minTouchTarget),
    );
  }
}
