import 'package:material_ui/material_ui.dart';

import '../design/contrast.dart';
import '../design/tokens.dart';
import '../design/typography.dart';

/// A station code such as `NS17` on its line colour. The text is black or white, whichever contrasts more, so
/// every line colour stays readable. Without a colour it uses neutral surface colours.
class StationCode extends StatelessWidget {
  const StationCode({super.key, required this.code, this.colour});

  final String code;
  final Color? colour;

  static Color textOn(Color background) =>
      contrastRatio(Colors.white, background) >= contrastRatio(Colors.black, background) ? Colors.white : Colors.black;

  @override
  Widget build(BuildContext context) {
    final scheme = Theme.of(context).colorScheme;
    final background = colour ?? scheme.surfaceContainerHighest;
    final foreground = colour == null ? scheme.onSurface : textOn(background);
    return DecoratedBox(
      decoration: BoxDecoration(color: background, borderRadius: BorderRadius.circular(Radii.s)),
      child: Padding(
        padding: const EdgeInsets.symmetric(horizontal: Space.xs + 2, vertical: 1),
        child: Text(
          code,
          style: withWeight(Theme.of(context).textTheme.labelMedium!, FontWeight.w700).copyWith(color: foreground),
        ),
      ),
    );
  }
}
