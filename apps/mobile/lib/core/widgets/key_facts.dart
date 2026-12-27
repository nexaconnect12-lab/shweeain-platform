import 'package:material_ui/material_ui.dart';

import '../../l10n/generated/app_localizations.dart';
import '../design/large_text.dart';
import '../design/tokens.dart';
import '../design/typography.dart';

/// One fact of [KeyFacts]; a null [value] reads "Not stated".
typedef KeyFact = ({IconData icon, String label, String? value});

/// The facts asked for first, two beside each other; below each other with large text.
class KeyFacts extends StatelessWidget {
  const KeyFacts({super.key, required this.facts});

  final List<KeyFact> facts;

  @override
  Widget build(BuildContext context) {
    final columns = isLargeText(context) ? 1 : 2;
    return DecoratedBox(
      decoration: BoxDecoration(
        color: Theme.of(context).colorScheme.surfaceContainer,
        borderRadius: BorderRadius.circular(Radii.m),
      ),
      child: Padding(
        padding: const EdgeInsets.all(Space.l),
        child: Column(
          spacing: Space.l,
          children: [
            for (var i = 0; i < facts.length; i += columns)
              Row(
                crossAxisAlignment: CrossAxisAlignment.start,
                spacing: Space.m,
                children: [
                  for (var j = i; j < i + columns; j++)
                    Expanded(child: j < facts.length ? _KeyFact(fact: facts[j]) : const SizedBox()),
                ],
              ),
          ],
        ),
      ),
    );
  }
}

class _KeyFact extends StatelessWidget {
  const _KeyFact({required this.fact});

  final KeyFact fact;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final muted = theme.colorScheme.onSurfaceVariant;
    final value = fact.value;
    final text = value ?? AppLocalizations.of(context).notStated;
    return Semantics(
      label: '${fact.label}: $text',
      excludeSemantics: true,
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        spacing: Space.s,
        children: [
          Icon(fact.icon, size: Sizes.iconM, color: theme.colorScheme.primary),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(fact.label, style: theme.textTheme.bodySmall?.copyWith(color: muted)),
                Text(
                  text,
                  style: value == null
                      ? theme.textTheme.bodyMedium?.copyWith(color: muted)
                      : withWeight(theme.textTheme.bodyMedium!, FontWeight.w600),
                ),
              ],
            ),
          ),
        ],
      ),
    );
  }
}
