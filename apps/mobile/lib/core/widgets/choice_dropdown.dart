import 'package:material_ui/material_ui.dart';

/// A drop-down list with short texts. It takes the full width and long texts wrap, so nothing is cut off or runs over.
class ChoiceDropdown<T> extends StatelessWidget {
  const ChoiceDropdown({super.key, required this.value, required this.onChanged, required this.items});

  final T value;
  final ValueChanged<T?> onChanged;

  /// The choices with their texts, in order.
  final List<(T, String)> items;

  @override
  Widget build(BuildContext context) => DropdownButton<T>(
    value: value,
    onChanged: onChanged,
    isExpanded: true,
    itemHeight: null,
    items: [for (final (value, text) in items) DropdownMenuItem(value: value, child: Text(text))],
  );
}
