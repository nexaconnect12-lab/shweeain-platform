import 'package:material_ui/material_ui.dart';

import '../design/tokens.dart';

/// A multiple choice shown as filter chips, for example several MRT stations
/// (OR within a category, SEARCH_ENGINE_DESIGN).
class SelectableChips<T> extends StatelessWidget {
  const SelectableChips({
    super.key,
    required this.options,
    required this.selected,
    required this.labelOf,
    required this.onChanged,
  });

  final List<T> options;
  final Set<T> selected;
  final String Function(T option) labelOf;
  final ValueChanged<Set<T>> onChanged;

  @override
  Widget build(BuildContext context) => Wrap(
    spacing: Space.s,
    runSpacing: Space.s,
    children: [
      for (final option in options)
        FilterChip(
          label: Text(labelOf(option)),
          selected: selected.contains(option),
          onSelected: (on) => onChanged(on ? {...selected, option} : ({...selected}..remove(option))),
        ),
    ],
  );
}
