import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/design/tokens.dart';
import '../../core/widgets/fact_row.dart';
import '../../core/widgets/selectable_chips.dart';
import '../../l10n/generated/app_localizations.dart';
import 'amenities.dart';

/// Shows [builder] once the amenity list is there; until then a progress bar, or what failed with "Try again".
class _WithAmenities extends ConsumerWidget {
  const _WithAmenities({required this.builder});

  final Widget Function(List<AmenityGroup> groups) builder;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    return switch (ref.watch(amenitiesProvider)) {
      AsyncData(:final value) => builder(value),
      AsyncError(isLoading: false) => Wrap(
        spacing: Space.s,
        crossAxisAlignment: WrapCrossAlignment.center,
        children: [
          Text(l10n.amenitiesLoadFailed),
          TextButton(onPressed: () => ref.invalidate(amenitiesProvider), child: Text(l10n.tryAgain)),
        ],
      ),
      _ => const LinearProgressIndicator(),
    };
  }
}

/// Amenities to tick, by group. One that is no longer offered appears only while it is ticked, so it can be removed.
class AmenityPicker extends StatelessWidget {
  const AmenityPicker({super.key, required this.selected, required this.max, required this.onChanged});

  final Set<int> selected;

  /// The most the server accepts.
  final int max;
  final ValueChanged<Set<int>> onChanged;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final language = Localizations.localeOf(context).languageCode;
    String label(Amenity a) {
      final name = a.name.resolve(language) ?? '#${a.id}';
      return a.active ? name : l10n.amenityRetired(name);
    }

    return _WithAmenities(
      builder: (groups) => Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          if (selected.length >= max) Text(l10n.amenitiesMax(max), style: theme.textTheme.bodyMedium),
          for (final group in groups)
            if ([
                  for (final a in group.amenities)
                    if (a.active || selected.contains(a.id)) a,
                ]
                case final offered when offered.isNotEmpty) ...[
              Padding(
                padding: const EdgeInsets.only(top: Space.m, bottom: Space.s),
                child: Text(group.name.resolve(language) ?? '', style: theme.textTheme.titleSmall),
              ),
              SelectableChips<Amenity>(
                options: offered,
                selected: {
                  for (final a in offered)
                    if (selected.contains(a.id)) a,
                },
                labelOf: label,
                onChanged: (chosen) {
                  final next = {...selected}
                    ..removeAll(offered.map((a) => a.id))
                    ..addAll(chosen.map((a) => a.id));
                  if (next.length <= max || next.length < selected.length) {
                    onChanged(next);
                  }
                },
              ),
            ],
        ],
      ),
    );
  }
}

/// The amenities of an ad, by group. What is not listed was not stated, which is never shown as "no"; on a room ad
/// [note] says to ask.
class AmenityFacts extends StatelessWidget {
  const AmenityFacts({super.key, required this.ids, this.note = true});

  final Set<int> ids;
  final bool note;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final language = Localizations.localeOf(context).languageCode;
    final muted = theme.colorScheme.onSurfaceVariant;
    if (ids.isEmpty) {
      return Text(l10n.notStated, style: theme.textTheme.bodyMedium?.copyWith(color: muted));
    }

    return _WithAmenities(
      builder: (groups) => Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          for (final group in groups)
            if ([
                  for (final a in group.amenities)
                    if (ids.contains(a.id)) ?a.name.resolve(language),
                ]
                case final names when names.isNotEmpty)
              FactRow(label: group.name.resolve(language) ?? '', value: names.join(', ')),
          if (note) ...[
            const SizedBox(height: Space.xs),
            Text(l10n.amenitiesDetailNote, style: theme.textTheme.bodySmall?.copyWith(color: muted)),
          ],
        ],
      ),
    );
  }
}
