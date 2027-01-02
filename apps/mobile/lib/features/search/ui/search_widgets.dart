import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/design/tokens.dart';
import '../../../core/format/formatters.dart';
import '../../../core/routing/app_routes.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../data/search_filter.dart';
import '../data/search_models.dart';
import '../state/recent_searches.dart';
import '../state/search_state.dart';
import 'search_labels.dart';

/// Shows the results of [filter] in the Search tab, from any page.
void openResults(BuildContext context, WidgetRef ref, SearchFilter filter) {
  ref.read(searchFilterProvider.notifier).apply(filter);
  context.go(AppRoutes.results);
}

/// Looks like a search field and opens the page for choosing a place. [fresh] starts a new search; otherwise the
/// present one is changed.
class PlaceSearchBar extends StatelessWidget {
  const PlaceSearchBar({super.key, this.fresh = false});

  final bool fresh;

  @override
  Widget build(BuildContext context) {
    final scheme = Theme.of(context).colorScheme;
    return SizedBox(
      width: double.infinity,
      child: OutlinedButton.icon(
        onPressed: () => context.push(fresh ? AppRoutes.newPlace : AppRoutes.place),
        style: OutlinedButton.styleFrom(
          alignment: AlignmentDirectional.centerStart,
          backgroundColor: scheme.surfaceContainerLowest,
          foregroundColor: scheme.onSurfaceVariant,
          padding: const EdgeInsets.symmetric(horizontal: Space.l, vertical: Space.m),
          minimumSize: const Size(0, 56),
        ),
        icon: Icon(Icons.search, color: scheme.primary),
        label: Text(AppLocalizations.of(context).placeSearchLabel),
      ),
    );
  }
}

/// Distances to choose one of. Wrapped, not scrolled sideways: the chosen one is always on screen.
class DistanceChoices extends StatelessWidget {
  const DistanceChoices({
    super.key,
    required this.note,
    required this.options,
    required this.label,
    required this.selected,
    required this.onSelected,
  });

  final String note;
  final List<int> options;
  final String Function(int meters) label;
  final int selected;
  final ValueChanged<int> onSelected;

  @override
  Widget build(BuildContext context) => Column(
    crossAxisAlignment: CrossAxisAlignment.start,
    children: [
      Text(note, style: Theme.of(context).textTheme.bodySmall),
      const SizedBox(height: Space.xs),
      Wrap(
        spacing: Space.s,
        runSpacing: Space.s,
        children: [
          for (final meters in options)
            ChoiceChip(label: Text(label(meters)), selected: selected == meters, onSelected: (_) => onSelected(meters)),
        ],
      ),
    ],
  );
}

/// The distances from the searched postal code.
class PostalDistanceChoices extends StatelessWidget {
  const PostalDistanceChoices({super.key, required this.code, required this.selected, required this.onSelected});

  final String code;
  final int selected;
  final ValueChanged<int> onSelected;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return DistanceChoices(
      note: l10n.postalDistanceNote(code),
      options: SearchOptions.pointDistances,
      label: (meters) => l10n.searchDistanceKilometres(Formatters.decimal(meters / 1000)),
      selected: selected,
      onSelected: onSelected,
    );
  }
}

/// A search to go back to: where, and with which filters.
class SearchTile extends ConsumerWidget {
  const SearchTile({super.key, required this.filter, this.name, this.icon = Icons.history});

  final SearchFilter filter;

  /// The name of a saved search; without one the place is the title.
  final String? name;
  final IconData icon;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final language = Localizations.localeOf(context).languageCode;
    // A saved search keeps area numbers only; the names come from the area list.
    final areas = filter.areas.every((a) => a.hasName) ? null : ref.watch(areasProvider).value;
    final place = SearchLabels.place(l10n, filter, language, areas);
    final details = name == null ? SearchLabels.filters(l10n, filter, language) : place;
    return ListTile(
      leading: Icon(icon),
      title: Text(name ?? place),
      subtitle: details == null ? null : Text(details),
      trailing: const Icon(Icons.chevron_right),
      onTap: () => openResults(context, ref, filter),
    );
  }
}

class PageHeading extends StatelessWidget {
  const PageHeading(this.text, {super.key});

  final String text;

  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.fromLTRB(Space.l, Space.l, Space.l, Space.s),
    child: Semantics(header: true, child: Text(text, style: Theme.of(context).textTheme.titleLarge)),
  );
}

/// "Continue your search" with a button that forgets the searches.
class RecentHeading extends ConsumerWidget {
  const RecentHeading({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    return Padding(
      padding: const EdgeInsetsDirectional.only(end: Space.s),
      child: Row(
        children: [
          Expanded(child: PageHeading(l10n.homeContinueTitle)),
          TextButton(onPressed: () => ref.read(recentSearchesProvider.notifier).clear(), child: Text(l10n.recentClear)),
        ],
      ),
    );
  }
}
