import 'package:material_ui/material_ui.dart';

import '../../l10n/generated/app_localizations.dart';
import '../design/tokens.dart';
import '../format/formatters.dart';

/// A straight-line distance, always labelled as such (agreement §6: MRT
/// distance in the MVP is straight-line, clearly labelled).
class DistanceLabel extends StatelessWidget {
  const DistanceLabel({super.key, required this.meters});

  final int meters;

  /// The text shown for [meters].
  static String text(AppLocalizations l10n, int meters) => meters < 1000
      ? l10n.distanceMeters(Formatters.meters(meters))
      : l10n.distanceKilometres(Formatters.kilometres(meters));

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final color = theme.colorScheme.onSurfaceVariant;

    return Row(
      mainAxisSize: MainAxisSize.min,
      children: [
        Icon(Icons.straighten, size: Sizes.iconS, color: color),
        const SizedBox(width: Space.xs),
        Flexible(
          child: Text(
            text(AppLocalizations.of(context), meters),
            style: theme.textTheme.bodySmall?.copyWith(color: color),
          ),
        ),
      ],
    );
  }
}
