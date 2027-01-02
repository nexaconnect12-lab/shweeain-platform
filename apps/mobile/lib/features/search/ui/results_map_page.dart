import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/routing/app_routes.dart';
import '../../../core/widgets/fit_text.dart';
import '../../../core/widgets/page_scaffold.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../state/search_state.dart';
import 'rooms_map.dart';

/// The rooms of the present search on a map.
class ResultsMapPage extends ConsumerWidget {
  const ResultsMapPage({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    return PageScaffold(
      appBar: AppBar(
        title: FitText(l10n.mapTitle),
        actions: [
          IconButton(
            onPressed: () => context.push(AppRoutes.searchFilters),
            tooltip: l10n.searchFilters,
            icon: const Icon(Icons.tune),
          ),
        ],
      ),
      body: RoomsMap(
        label: l10n.mapTitle,
        filter: ref.watch(searchFilterProvider),
        notes: (shown, onMap, {required failed}) {
          final without = (shown?.items.length ?? 0) - onMap;
          return [
            if (!failed) ...[
              if (shown != null && shown.items.isEmpty) l10n.mapEmpty else l10n.mapRoughNote,
              if (shown?.nextCursor != null) l10n.mapNotAll(shown!.items.length),
              if (without > 0) l10n.mapWithoutPlace(without),
            ],
          ];
        },
      ),
    );
  }
}
