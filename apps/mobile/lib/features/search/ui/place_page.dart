import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/design/tokens.dart';
import '../../../core/widgets/fit_text.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../saved/state/saved_state.dart';
import '../data/search_filter.dart';
import '../data/search_models.dart';
import '../state/recent_searches.dart';
import '../state/search_state.dart';
import 'area_picker_page.dart';
import 'filters_page.dart';
import 'search_widgets.dart';
import 'station_picker_page.dart';

/// Where to search: MRT stations and lines, areas, or an earlier search. "Show N rooms" applies the choice; closing
/// the page keeps the old one.
class PlacePage extends ConsumerStatefulWidget {
  const PlacePage({super.key, this.fresh = false});

  /// Starts without the present place and filters (from the home page).
  final bool fresh;

  @override
  ConsumerState<PlacePage> createState() => _PlacePageState();
}

class _PlacePageState extends ConsumerState<PlacePage> {
  late SearchFilter _draft = widget.fresh ? const SearchFilter() : ref.read(searchFilterProvider);
  late SearchFilter _counted = _draft;
  Timer? _countTimer;

  @override
  void dispose() {
    _countTimer?.cancel();
    super.dispose();
  }

  void _change(SearchFilter draft) {
    setState(() => _draft = draft);
    _countTimer?.cancel();
    _countTimer = Timer(FiltersPage.countDelay, () => setState(() => _counted = _draft));
  }

  void _stationsChanged(StationSelection selection) {
    final none = selection.stations.isEmpty && selection.lines.isEmpty;
    _change(
      _draft.copyWith(
        stations: selection.stations,
        lines: selection.lines,
        // No station: no distance. A first one gets the default distance (1 km). Otherwise the person's choice
        // stays, including "any".
        maxDistanceM: none
            ? () => null
            : _draft.hasStations
            ? null
            : () => SearchOptions.defaultDistance,
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final stations = _draft.stations.length + _draft.lines.length;
    String counted(String label, int count) => count == 0 ? label : '$label ($count)';

    return DefaultTabController(
      length: 3,
      initialIndex: !_draft.hasStations && _draft.areas.isNotEmpty ? 1 : 0,
      child: Scaffold(
        appBar: AppBar(
          title: FitText(l10n.placePickerTitle),
          bottom: TabBar(
            tabs: [
              Tab(child: FitText(counted(l10n.searchStationsShort, stations))),
              Tab(child: FitText(counted(l10n.searchAreasShort, _draft.areas.length))),
              Tab(child: FitText(l10n.placeRecentTab)),
            ],
          ),
        ),
        body: TabBarView(
          children: [
            StationPicker(initial: StationSelection.of(_draft), onChanged: _stationsChanged),
            AreaPicker(
              initial: _draft.areas,
              onChanged: (areas) => _change(_draft.copyWith(areas: areas)),
            ),
            const _EarlierSearches(),
          ],
        ),
        bottomNavigationBar: SafeArea(
          child: Padding(
            padding: const EdgeInsets.all(Space.l),
            child: ShowRoomsButton(filter: _counted, enabled: true, onPressed: () => openResults(context, ref, _draft)),
          ),
        ),
      ),
    );
  }
}

/// The last searches on this phone, and the saved ones of someone signed in.
class _EarlierSearches extends ConsumerWidget {
  const _EarlierSearches();

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final recent = ref.watch(recentSearchesProvider).value ?? const [];
    final saved = ref.watch(savedSearchesProvider).value ?? const [];
    if (recent.isEmpty && saved.isEmpty) {
      return Padding(padding: const EdgeInsets.all(Space.l), child: Text(l10n.placeRecentEmpty));
    }

    return ListView(
      padding: const EdgeInsets.only(bottom: Space.xl),
      children: [
        if (recent.isNotEmpty) ...[const RecentHeading(), for (final filter in recent) SearchTile(filter: filter)],
        if (saved.isNotEmpty) ...[
          PageHeading(l10n.placeSavedTitle),
          for (final search in saved) SearchTile(filter: search.filter, name: search.name, icon: Icons.bookmark_border),
        ],
      ],
    );
  }
}
