import 'package:material_ui/material_ui.dart';

import '../../l10n/generated/app_localizations.dart';
import '../design/tokens.dart';
import 'selectable_chips.dart';

/// How people may reach the poster of a room ad or a room request. The chat in the app is not a choice: without it, an
/// ad or a request could be impossible to answer (K-211).
class ContactChannelsPicker extends StatelessWidget {
  const ContactChannelsPicker({super.key, required this.selected, required this.onChanged});

  static const _chat = 'in_app_chat';
  static const _others = ['phone', 'whatsapp', 'telegram', 'viber'];

  final Iterable<Object?> selected;

  /// The chosen channels in their usual order, the chat always first.
  final ValueChanged<List<String>> onChanged;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Row(
          children: [
            Icon(Icons.check_circle, color: theme.colorScheme.primary),
            const SizedBox(width: Space.s),
            Expanded(child: Text(l10n.contactChatAlways, style: theme.textTheme.bodyLarge)),
          ],
        ),
        const SizedBox(height: Space.m),
        SelectableChips<String>(
          options: _others,
          selected: {
            for (final c in _others)
              if (selected.contains(c)) c,
          },
          labelOf: (c) => switch (c) {
            'phone' => l10n.contactKindPhone,
            'whatsapp' => 'WhatsApp',
            'telegram' => 'Telegram',
            _ => 'Viber',
          },
          onChanged: (s) => onChanged([
            _chat,
            for (final c in _others)
              if (s.contains(c)) c,
          ]),
        ),
      ],
    );
  }
}
