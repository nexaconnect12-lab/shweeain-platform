import 'package:material_ui/material_ui.dart';

import '../../l10n/generated/app_localizations.dart';
import '../design/tokens.dart';
import '../design/typography.dart';

/// A labelled fact. A missing value shows "Not stated", never zero or "no".
class FactRow extends StatelessWidget {
  /// A text fact; null when the advertiser did not give it.
  const FactRow({super.key, required this.label, required this.value});

  /// A yes/no fact; null when the advertiser did not give it.
  const FactRow.flag({
    super.key,
    required this.label,
    required bool? value,
    required String whenTrue,
    required String whenFalse,
  }) : value = value == null ? null : (value ? whenTrue : whenFalse);

  final String label;

  /// The value shown, or null for "Not stated".
  final String? value;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final l10n = AppLocalizations.of(context);
    final known = value != null;

    return Semantics(
      label: '$label: ${value ?? l10n.notStated}',
      excludeSemantics: true,
      child: Padding(
        padding: const EdgeInsets.symmetric(vertical: Space.xs),
        child: Wrap(
          spacing: Space.s,
          children: [
            Text(label, style: theme.textTheme.bodyMedium?.copyWith(color: theme.colorScheme.onSurfaceVariant)),
            Text(
              value ?? l10n.notStated,
              // Unknown values are marked by wording and colour; Myanmar has no italic.
              style: known
                  ? withWeight(theme.textTheme.bodyMedium!, FontWeight.w600)
                  : theme.textTheme.bodyMedium?.copyWith(color: theme.colorScheme.onSurfaceVariant),
            ),
          ],
        ),
      ),
    );
  }
}
