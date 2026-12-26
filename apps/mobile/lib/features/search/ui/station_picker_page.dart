import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api/api_error_view.dart';
import '../../../core/design/tokens.dart';
import '../../../core/widgets/fit_text.dart';
import '../../../core/widgets/station_code.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../data/search_filter.dart';
import '../data/search_models.dart';
import '../state/search_state.dart';

/// Choose MRT stations by name or code, and whole lines. Several stations or lines match with OR
/// (agreement §6). Changes apply when the person taps Done; closing the page keeps the old choice.
///
/// With [selection] the page edits that choice instead of the search filter and returns the result to the caller as a
/// [StationSelection] (Room Wanted requests, Phase 15), within [maxStations] and [maxLines].
class StationPickerPage extends ConsumerStatefulWidget {
  const StationPickerPage({
    super.key,
    this.selection,
    this.maxStations = SearchOptions.maxStations,
    this.maxLines = SearchOptions.maxLines,
  });

  final StationSelection? selection;
  final int maxStations;
  final int maxLines;

  /// Suggestions are requested once typing pauses.
  static const debounce = Duration(milliseconds: 300);

  @override
  ConsumerState<StationPickerPage> createState() => _StationPickerPageState();
}

class _StationPickerPageState extends ConsumerState<StationPickerPage> {
  final _controller = TextEditingController();
  Timer? _debounce;
  String _query = '';
  late Set<SelectedStation> _stations;
  late Set<String> _lines;

  @override
  void initState() {
    super.initState();
    final selection = widget.selection ?? StationSelection.of(ref.read(searchFilterProvider));
    _stations = {...selection.stations};
    _lines = {...selection.lines};
  }

  @override
  void dispose() {
    _debounce?.cancel();
    _controller.dispose();
    super.dispose();
  }

  void _onChanged(String text) {
    _debounce?.cancel();
    _debounce = Timer(StationPickerPage.debounce, () {
      final trimmed = text.trim();
      // The API accepts 1 to 40 characters.
      setState(() => _query = trimmed.length > 40 ? trimmed.substring(0, 40) : trimmed);
    });
  }

  void _toggleStation(StationSuggestion station) {
    final selected = SelectedStation(id: station.stationId, nameEn: station.name.en, nameMy: station.name.my);
    if (_stations.contains(selected)) {
      setState(() => _stations.remove(selected));
    } else if (_stations.length >= widget.maxStations) {
      _explainLimit();
    } else {
      setState(() => _stations.add(selected));
    }
  }

  void _toggleLine(String code, bool selected) {
    if (!selected) {
      setState(() => _lines.remove(code));
    } else if (_lines.length >= widget.maxLines) {
      _explainLimit();
    } else {
      setState(() => _lines.add(code));
    }
  }

  /// The API accepts at most 30 stations and 10 lines in one search.
  void _explainLimit() {
    final l10n = AppLocalizations.of(context);
    ScaffoldMessenger.of(context)
      ..hideCurrentSnackBar()
      ..showSnackBar(SnackBar(content: Text(l10n.stationLimit(widget.maxStations, widget.maxLines))));
  }

  void _done() {
    if (widget.selection != null) {
      Navigator.of(context).pop(StationSelection(stations: _stations, lines: _lines));
      return;
    }

    ref
        .read(searchFilterProvider.notifier)
        .update(
          (f) => f.copyWith(
            stations: _stations,
            lines: _lines,
            // No location: no distance. A first location gets the default distance (1 km). Otherwise the
            // person's choice stays, including "any".
            maxDistanceM: _stations.isEmpty && _lines.isEmpty
                ? () => null
                : f.hasStations
                ? null
                : () => SearchOptions.defaultDistance,
          ),
        );
    Navigator.of(context).pop();
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final language = Localizations.localeOf(context).languageCode;

    return Scaffold(
      appBar: AppBar(
        title: FitText(l10n.stationPickerTitle),
        actions: [TextButton(onPressed: _done, child: Text(l10n.stationPickerDone))],
      ),
      body: ListView(
        padding: const EdgeInsets.only(bottom: Space.xl),
        children: [
          Padding(
            padding: const EdgeInsets.all(Space.l),
            child: TextField(
              controller: _controller,
              autofocus: true,
              maxLength: 40,
              textInputAction: TextInputAction.search,
              onChanged: _onChanged,
              decoration: InputDecoration(
                prefixIcon: const Icon(Icons.search),
                label: FitText(l10n.stationSearchHint),
                counterText: '',
              ),
            ),
          ),
          if (_stations.isNotEmpty) ...[
            _Heading(l10n.stationSelectedTitle),
            Padding(
              padding: const EdgeInsets.symmetric(horizontal: Space.l),
              child: Wrap(
                spacing: Space.s,
                runSpacing: Space.s,
                children: [
                  for (final station in _stations)
                    InputChip(
                      label: Text(station.label(language)),
                      onDeleted: () => setState(() => _stations.remove(station)),
                      deleteButtonTooltipMessage: l10n.searchRemoveLocation(station.label(language)),
                    ),
                ],
              ),
            ),
          ],
          if (_query.isEmpty) ...[
            Padding(
              padding: const EdgeInsets.symmetric(horizontal: Space.l, vertical: Space.s),
              child: Text(l10n.stationSearchPrompt, style: theme.textTheme.bodyMedium),
            ),
            _Heading(l10n.stationLinesTitle),
            _LineChoices(selected: _lines, onChanged: _toggleLine),
          ] else
            _Suggestions(query: _query, isSelected: (id) => _stations.any((s) => s.id == id), onToggle: _toggleStation),
        ],
      ),
    );
  }
}

class _Heading extends StatelessWidget {
  const _Heading(this.text);

  final String text;

  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.fromLTRB(Space.l, Space.l, Space.l, Space.s),
    child: Semantics(
      header: true,
      child: Text(
        text,
        style: Theme.of(context).textTheme.titleSmall?.copyWith(color: Theme.of(context).colorScheme.primary),
      ),
    ),
  );
}

class _LineChoices extends ConsumerWidget {
  const _LineChoices({required this.selected, required this.onChanged});

  final Set<String> selected;
  final void Function(String code, bool selected) onChanged;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final language = Localizations.localeOf(context).languageCode;
    return switch (ref.watch(transitLinesProvider)) {
      AsyncData(:final value) => Padding(
        padding: const EdgeInsets.symmetric(horizontal: Space.l),
        child: Wrap(
          spacing: Space.s,
          runSpacing: Space.s,
          children: [
            for (final line in value)
              FilterChip(
                // Not as the avatar: that is a small square and cuts off a code of three letters.
                label: Row(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    StationCode(code: line.code, colour: line.colour),
                    const SizedBox(width: Space.s),
                    Flexible(child: Text(line.name.resolve(language) ?? line.code)),
                  ],
                ),
                selected: selected.contains(line.code),
                onSelected: (value) => onChanged(line.code, value),
              ),
          ],
        ),
      ),
      AsyncError(:final error) => ApiErrorView(error: error, onRetry: () => ref.invalidate(transitLinesProvider)),
      _ => const Padding(
        padding: EdgeInsets.all(Space.l),
        child: Center(child: CircularProgressIndicator()),
      ),
    };
  }
}

class _Suggestions extends ConsumerWidget {
  const _Suggestions({required this.query, required this.isSelected, required this.onToggle});

  final String query;
  final bool Function(int stationId) isSelected;
  final ValueChanged<StationSuggestion> onToggle;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final language = Localizations.localeOf(context).languageCode;
    return switch (ref.watch(stationSuggestionsProvider(query))) {
      AsyncData(:final value) when value.isEmpty => Padding(
        padding: const EdgeInsets.all(Space.l),
        child: Text(l10n.stationSearchEmpty),
      ),
      AsyncData(:final value) => Column(
        children: [
          for (final station in value)
            CheckboxListTile(
              value: isSelected(station.stationId),
              onChanged: (_) => onToggle(station),
              title: Text(station.name.resolve(language) ?? station.lines.map((l) => l.stationCode).join(' ')),
              subtitle: Wrap(
                spacing: Space.xs,
                runSpacing: Space.xs,
                crossAxisAlignment: WrapCrossAlignment.center,
                children: [
                  for (final line in station.lines) StationCode(code: line.stationCode, colour: line.colour),
                  if (station.interchange) Text(l10n.stationInterchange),
                ],
              ),
            ),
        ],
      ),
      AsyncError(:final error) => ApiErrorView(
        error: error,
        onRetry: () => ref.invalidate(stationSuggestionsProvider(query)),
      ),
      _ => const Padding(
        padding: EdgeInsets.all(Space.l),
        child: Center(child: CircularProgressIndicator()),
      ),
    };
  }
}

/// Chosen stations and lines, when the picker is used outside the search.
@immutable
class StationSelection {
  const StationSelection({this.stations = const {}, this.lines = const {}});

  factory StationSelection.of(SearchFilter filter) => StationSelection(stations: filter.stations, lines: filter.lines);

  final Set<SelectedStation> stations;
  final Set<String> lines;
}
