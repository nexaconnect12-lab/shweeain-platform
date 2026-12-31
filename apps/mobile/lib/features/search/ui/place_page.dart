import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/design/large_text.dart';
import '../../../core/design/tokens.dart';
import '../../../core/widgets/above_keyboard.dart';
import '../../../core/widgets/fit_text.dart';
import '../../../core/widgets/page_scaffold.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../saved/state/saved_state.dart';
import '../data/search_filter.dart';
import '../data/search_models.dart';
import '../state/recent_searches.dart';
import '../state/search_state.dart';
import 'area_picker_page.dart';
import 'filters_page.dart';
import 'postal_picker.dart';
import 'search_widgets.dart';
import 'station_picker_page.dart';

/// Where to search: MRT stations and lines, areas, near a postal code, or an earlier search. "Show N rooms" applies the choice; closing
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
  bool _lookingUp = false;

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

  /// Going to another tab closes the keyboard: it belongs to a field that is then out of sight. Depth 0 are the tabs
  /// themselves, not a list or a field in one of them.
  bool _tabMoved(ScrollStartNotification start) {
    if (start.depth == 0) {
      FocusManager.instance.primaryFocus?.unfocus();
    }
    return false;
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final stations = _draft.stations.length + _draft.lines.length;
    final tabs = tabHeight(context);
    String counted(String label, int count) => count == 0 ? label : '$label ($count)';

    return DefaultTabController(
      length: 4,
      initialIndex: _draft.hasStations
          ? 0
          : _draft.areas.isNotEmpty
          ? 1
          : _draft.near != null
          ? 2
          : 0,
      child: PageScaffold(
        appBar: AppBar(
          title: FitText(l10n.placePickerTitle),
          bottom: TabBar(
            // Sideways when needed: four tabs of equal width would make their words too small to read.
            isScrollable: true,
            tabAlignment: TabAlignment.start,
            tabs: [
              Tab(height: tabs, text: counted(l10n.searchStationsShort, stations)),
              Tab(height: tabs, text: counted(l10n.searchAreasShort, _draft.areas.length)),
              Tab(height: tabs, text: counted(l10n.postalCodeLabel, _draft.near == null ? 0 : 1)),
              Tab(height: tabs, text: l10n.placeRecentTab),
            ],
          ),
        ),
        body: NotificationListener<ScrollStartNotification>(
          onNotification: _tabMoved,
          child: TabBarView(
            children: [
              StationPicker(initial: StationSelection.of(_draft), onChanged: _stationsChanged),
              AreaPicker(
                initial: _draft.areas,
                onChanged: (areas) => _change(_draft.copyWith(areas: areas)),
              ),
              PostalPicker(
                initial: _draft.near,
                meters: _draft.nearDistanceM,
                onChanged: (point, meters) => _change(_draft.withPoint(point, meters)),
                onLookingUp: (value) => setState(() => _lookingUp = value),
              ),
              const _EarlierSearches(),
            ],
          ),
        ),
        bottomNavigationBar: AboveKeyboard(
          child: SafeArea(
            child: Padding(
              padding: const EdgeInsets.all(Space.l),
              child: ShowRoomsButton(
                filter: _counted,
                // Waits for a postal code that is being looked up, which would otherwise be left out unseen.
                enabled: !_lookingUp,
                onPressed: () => openResults(context, ref, _draft),
              ),
            ),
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
