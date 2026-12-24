import 'package:material_ui/material_ui.dart';

/// Design tokens: the only place where raw colours, sizes and durations live.
///
/// Palette (owner decision, Phase 04): gold for brand moments ("Shwe" means
/// gold) and deep teal for actions, because gold alone does not reach WCAG AA
/// contrast for text on white. Every text pair below is checked by
/// `test/core/design/design_tokens_test.dart`.
abstract final class BrandColors {
  /// Decorative brand gold (logo mark, highlights). Never used for text.
  static const gold = Color(0xFFD4A017);

  /// Deep teal, the main action colour in the light theme.
  static const teal = Color(0xFF0F5E63);
}

/// Spacing scale in logical pixels (4-point grid).
abstract final class Space {
  static const xs = 4.0;
  static const s = 8.0;
  static const m = 12.0;
  static const l = 16.0;
  static const xl = 24.0;
  static const xxl = 32.0;
  static const xxxl = 48.0;
}

/// Corner radii.
abstract final class Radii {
  static const s = 8.0;
  static const m = 12.0;
  static const l = 16.0;
  static const pill = 999.0;
}

/// Sizes with an accessibility meaning.
abstract final class Sizes {
  /// Minimum touch target: 48 dp on Android, which also meets the 44 pt
  /// minimum on iOS (NFR-ACC-01).
  static const minTouchTarget = 48.0;

  static const iconS = 16.0;
  static const iconM = 24.0;
  static const iconL = 48.0;
}

/// Animation durations.
abstract final class Motion {
  static const short = Duration(milliseconds: 150);
  static const medium = Duration(milliseconds: 250);
}

/// Material 3 colour roles for the light theme.
const lightColorScheme = ColorScheme(
  brightness: Brightness.light,
  primary: BrandColors.teal,
  onPrimary: Color(0xFFFFFFFF),
  primaryContainer: Color(0xFFB8EBE8),
  onPrimaryContainer: Color(0xFF002022),
  secondary: Color(0xFF4A6365),
  onSecondary: Color(0xFFFFFFFF),
  secondaryContainer: Color(0xFFCCE8E9),
  onSecondaryContainer: Color(0xFF051F21),
  tertiary: Color(0xFF7A5900),
  onTertiary: Color(0xFFFFFFFF),
  tertiaryContainer: Color(0xFFFFDEA3),
  onTertiaryContainer: Color(0xFF261900),
  error: Color(0xFFBA1A1A),
  onError: Color(0xFFFFFFFF),
  errorContainer: Color(0xFFFFDAD6),
  onErrorContainer: Color(0xFF410002),
  surface: Color(0xFFF8FAF9),
  onSurface: Color(0xFF191C1C),
  onSurfaceVariant: Color(0xFF3F4949),
  surfaceContainerLowest: Color(0xFFFFFFFF),
  surfaceContainerLow: Color(0xFFF2F4F3),
  surfaceContainer: Color(0xFFECEEED),
  surfaceContainerHigh: Color(0xFFE6E9E8),
  surfaceContainerHighest: Color(0xFFE1E3E2),
  outline: Color(0xFF6F7979),
  outlineVariant: Color(0xFFBEC8C8),
  inverseSurface: Color(0xFF2D3131),
  onInverseSurface: Color(0xFFEFF1F0),
  inversePrimary: Color(0xFF82D3D0),
  shadow: Color(0xFF000000),
  scrim: Color(0xFF000000),
  surfaceTint: BrandColors.teal,
);

/// Material 3 colour roles for the dark theme.
const darkColorScheme = ColorScheme(
  brightness: Brightness.dark,
  primary: Color(0xFF82D3D0),
  onPrimary: Color(0xFF003739),
  primaryContainer: Color(0xFF004F52),
  onPrimaryContainer: Color(0xFF9EF0EC),
  secondary: Color(0xFFB0CCCD),
  onSecondary: Color(0xFF1B3436),
  secondaryContainer: Color(0xFF324B4D),
  onSecondaryContainer: Color(0xFFCCE8E9),
  tertiary: Color(0xFFF5BE48),
  onTertiary: Color(0xFF402D00),
  tertiaryContainer: Color(0xFF5C4200),
  onTertiaryContainer: Color(0xFFFFDEA3),
  error: Color(0xFFFFB4AB),
  onError: Color(0xFF690005),
  errorContainer: Color(0xFF93000A),
  onErrorContainer: Color(0xFFFFDAD6),
  surface: Color(0xFF101415),
  onSurface: Color(0xFFE0E3E3),
  onSurfaceVariant: Color(0xFFBEC8C8),
  surfaceContainerLowest: Color(0xFF0B0F0F),
  surfaceContainerLow: Color(0xFF191C1C),
  surfaceContainer: Color(0xFF1D2020),
  surfaceContainerHigh: Color(0xFF272B2B),
  surfaceContainerHighest: Color(0xFF323535),
  outline: Color(0xFF899393),
  outlineVariant: Color(0xFF3F4949),
  inverseSurface: Color(0xFFE0E3E3),
  onInverseSurface: Color(0xFF2D3131),
  inversePrimary: BrandColors.teal,
  shadow: Color(0xFF000000),
  scrim: Color(0xFF000000),
  surfaceTint: Color(0xFF82D3D0),
);

/// Colours outside the Material roles: verified badges and the brand gold.
@immutable
class AppColors extends ThemeExtension<AppColors> {
  const AppColors({
    required this.successContainer,
    required this.onSuccessContainer,
    required this.brandGold,
    required this.onBrandGold,
  });

  /// Background and text of a verification badge.
  final Color successContainer;
  final Color onSuccessContainer;

  /// Decorative brand gold.
  final Color brandGold;

  /// Text on the brand gold (gold itself is never text).
  final Color onBrandGold;

  static const light = AppColors(
    successContainer: Color(0xFFC8F0D2),
    onSuccessContainer: Color(0xFF00210C),
    brandGold: BrandColors.gold,
    onBrandGold: Color(0xFF261900),
  );

  static const dark = AppColors(
    successContainer: Color(0xFF00522A),
    onSuccessContainer: Color(0xFFA9F5BE),
    brandGold: BrandColors.gold,
    onBrandGold: Color(0xFF261900),
  );

  @override
  AppColors copyWith({Color? successContainer, Color? onSuccessContainer, Color? brandGold, Color? onBrandGold}) =>
      AppColors(
        successContainer: successContainer ?? this.successContainer,
        onSuccessContainer: onSuccessContainer ?? this.onSuccessContainer,
        brandGold: brandGold ?? this.brandGold,
        onBrandGold: onBrandGold ?? this.onBrandGold,
      );

  @override
  AppColors lerp(AppColors? other, double t) {
    if (other == null) {
      return this;
    }

    return AppColors(
      successContainer: Color.lerp(successContainer, other.successContainer, t)!,
      onSuccessContainer: Color.lerp(onSuccessContainer, other.onSuccessContainer, t)!,
      brandGold: Color.lerp(brandGold, other.brandGold, t)!,
      onBrandGold: Color.lerp(onBrandGold, other.onBrandGold, t)!,
    );
  }
}

/// Short access to [AppColors] from a [BuildContext].
extension AppColorsContext on BuildContext {
  AppColors get appColors => Theme.of(this).extension<AppColors>()!;
}
