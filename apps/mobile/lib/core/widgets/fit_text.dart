import 'package:material_ui/material_ui.dart';

/// A text for places that allow one line only: the title in an app bar, the label of a text field. When it does not
/// fit (large text, long Myanmar words) it becomes smaller instead of being cut off.
class FitText extends StatelessWidget {
  const FitText(this.text, {super.key, this.wrap = false});

  final String text;

  /// For long titles in an app bar: the text goes onto a second line first, so it shrinks much less.
  final bool wrap;

  @override
  Widget build(BuildContext context) => wrap
      ? LayoutBuilder(
          builder: (context, constraints) => _fit(
            ConstrainedBox(
              constraints: BoxConstraints(maxWidth: constraints.maxWidth * 1.4),
              // The app bar would otherwise put "…" after the first line.
              child: Text(text, softWrap: true, overflow: TextOverflow.clip),
            ),
          ),
        )
      : _fit(Text(text));

  Widget _fit(Widget child) =>
      FittedBox(fit: BoxFit.scaleDown, alignment: AlignmentDirectional.centerStart, child: child);
}
