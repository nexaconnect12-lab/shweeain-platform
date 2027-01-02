import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api/api_error_view.dart';
import '../../../core/design/tokens.dart';
import '../../../core/widgets/fit_text.dart';
import '../../../core/widgets/loading.dart';
import '../../../core/widgets/page_scaffold.dart';
import '../../../core/widgets/station_code.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../data/search_filter.dart';
import '../data/search_models.dart';
import '../state/search_state.dart';

/// Choose MRT stations and lines outside the search (Room Wanted requests); returns a [StationSelection].
class StationPickerPage extends StatefulWidget {
  const StationPickerPage({
    super.key,
    required this.selection,
    this.maxStations = SearchOptions.maxStations,
    this.maxLines = SearchOptions.maxLines,
  });

  final StationSelection selection;
  final int maxStations;
  final int maxLines;

  @override
  State<StationPickerPage> createState() => _StationPickerPageState();
}

class _StationPickerPageState extends State<StationPickerPage> {
  late StationSelection _selection = widget.selection;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return PageScaffold(
      appBar: AppBar(
        title: FitText(l10n.stationPickerTitle),
        actions: [
          TextButton(onPressed: () => Navigator.of(context).pop(_selection), child: FitText(l10n.stationPickerDone)),
        ],
      ),
      body: StationPicker(
        initial: widget.selection,
        maxStations: widget.maxStations,
        maxLines: widget.maxLines,
        autofocus: true,
        onChanged: (selection) => _selection = selection,
      ),
    );
  }
}

/// MRT stations by name or code, and whole lines. Several stations or lines match with OR (agreement §6).
class StationPicker extends ConsumerStatefulWidget {
  const StationPicker({
    super.key,
    required this.initial,
    required this.onChanged,
    this.maxStations = SearchOptions.maxStations,
    this.maxLines = SearchOptions.maxLines,
    this.autofocus = false,
  });

  final StationSelection initial;
  final ValueChanged<StationSelection> onChanged;
  final int maxStations;
  final int maxLines;
  final bool autofocus;

  /// Suggestions are requested once typing pauses.
  static const debounce = Duration(milliseconds: 300);

  @override
  ConsumerState<StationPicker> createState() => _StationPickerState();
}

class _StationPickerState extends ConsumerState<StationPicker> {
  final _controller = TextEditingController();
  Timer? _debounce;
  String _query = '';
  late final Set<SelectedStation> _stations = {...widget.initial.stations};
  late final Set<String> _lines = {...widget.initial.lines};

  @override
  void dispose() {
    _debounce?.cancel();
    _controller.dispose();
    super.dispose();
  }

  void _onChanged(String text) {
    _debounce?.cancel();
    _debounce = Timer(StationPicker.debounce, () {
      final trimmed = text.trim();
      // The API accepts 1 to 40 characters.
      setState(() => _query = trimmed.length > 40 ? trimmed.substring(0, 40) : trimmed);
    });
  }

  void _toggleStation(StationSuggestion station) {
    final selected = SelectedStation(id: station.stationId, nameEn: station.name.en, nameMy: station.name.my);
    if (_stations.contains(selected)) {
      _change(() => _stations.remove(selected));
    } else if (_stations.length >= widget.maxStations) {
      _explainLimit();
    } else {
      _change(() => _stations.add(selected));
    }
  }

  /// A whole line includes its stations, so it replaces the ones chosen on it.
  void _toggleLine(String code, bool selected) {
    if (!selected) {
      _change(() => _lines.remove(code));
    } else if (_lines.length >= widget.maxLines) {
      _explainLimit();
    } else {
      final onLine = {for (final s in ref.read(stationsByLineProvider).value?[code] ?? const []) s.stationId};
      _change(() {
        _lines.add(code);
        _stations.removeWhere((s) => onLine.contains(s.id));
      });
    }
  }

  /// The API accepts at most 30 stations and 10 lines in one search.
  void _explainLimit() {
    final l10n = AppLocalizations.of(context);
    ScaffoldMessenger.of(context)
      ..hideCurrentSnackBar()
      ..showSnackBar(SnackBar(content: Text(l10n.stationLimit(widget.maxStations, widget.maxLines))));
  }

  void _change(VoidCallback change) {
    setState(change);
    widget.onChanged(StationSelection(stations: {..._stations}, lines: {..._lines}));
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final language = Localizations.localeOf(context).languageCode;

    return ListView(
      keyboardDismissBehavior: ScrollViewKeyboardDismissBehavior.onDrag,
      padding: const EdgeInsets.only(bottom: Space.xl),
      children: [
        Padding(
          padding: const EdgeInsets.all(Space.l),
          child: TextField(
            controller: _controller,
            autofocus: widget.autofocus,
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
                    onDeleted: () => _change(() => _stations.remove(station)),
                    deleteButtonTooltipMessage: l10n.searchRemoveLocation(station.label(language)),
                  ),
              ],
            ),
          ),
        ],
        if (_query.isEmpty) ...[
          _Heading(l10n.stationsByLineTitle),
          _Lines(
            lines: _lines,
            isSelected: (id) => _stations.any((s) => s.id == id),
            onLine: _toggleLine,
            onStation: _toggleStation,
          ),
        ] else
          _Suggestions(query: _query, isSelected: (id) => _stations.any((s) => s.id == id), onToggle: _toggleStation),
      ],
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

/// Every line, opening to its stations.
class _Lines extends ConsumerWidget {
  const _Lines({required this.lines, required this.isSelected, required this.onLine, required this.onStation});

  final Set<String> lines;
  final bool Function(int stationId) isSelected;
  final void Function(String code, bool selected) onLine;
  final ValueChanged<StationSuggestion> onStation;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final language = Localizations.localeOf(context).languageCode;
    return switch (ref.watch(transitLinesProvider)) {
      AsyncData(:final value) => Column(
        children: [
          for (final line in value)
            ExpansionTile(
              key: PageStorageKey('line ${line.code}'),
              shape: const Border(),
              title: Wrap(
                spacing: Space.s,
                crossAxisAlignment: WrapCrossAlignment.center,
                children: [
                  StationCode(code: line.code, colour: line.colour),
                  Text(line.name.resolve(language) ?? line.code),
                ],
              ),
              subtitle: lines.contains(line.code) ? Text(l10n.stationWholeLine) : null,
              children: [
                CheckboxListTile(
                  value: lines.contains(line.code),
                  onChanged: (value) => onLine(line.code, value ?? false),
                  title: Text(l10n.stationWholeLine),
                ),
                _LineStations(
                  line: line.code,
                  whole: lines.contains(line.code),
                  isSelected: isSelected,
                  onToggle: onStation,
                ),
              ],
            ),
        ],
      ),
      AsyncError(:final error) => ApiErrorView(error: error, onRetry: () => ref.invalidate(transitLinesProvider)),
      _ => const Padding(padding: EdgeInsets.all(Space.l), child: Loading()),
    };
  }
}

class _LineStations extends ConsumerWidget {
  const _LineStations({required this.line, required this.whole, required this.isSelected, required this.onToggle});

  final String line;

  /// The whole line is chosen, and with it every station.
  final bool whole;
  final bool Function(int stationId) isSelected;
  final ValueChanged<StationSuggestion> onToggle;

  @override
  Widget build(BuildContext context, WidgetRef ref) => switch (ref.watch(stationsByLineProvider)) {
    AsyncData(:final value) => Column(
      children: [
        for (final station in value[line] ?? const <StationSuggestion>[])
          _StationTile(
            station: station,
            selected: whole || isSelected(station.stationId),
            onToggle: whole ? null : () => onToggle(station),
          ),
      ],
    ),
    AsyncError(:final error) => ApiErrorView(error: error, onRetry: () => ref.invalidate(stationsByLineProvider)),
    _ => const Padding(padding: EdgeInsets.all(Space.l), child: Loading()),
  };
}

/// A station with its codes; without [onToggle] it is included in a chosen line.
class _StationTile extends StatelessWidget {
  const _StationTile({required this.station, required this.selected, required this.onToggle});

  final StationSuggestion station;
  final bool selected;
  final VoidCallback? onToggle;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final language = Localizations.localeOf(context).languageCode;
    return CheckboxListTile(
      value: selected,
      onChanged: onToggle == null ? null : (_) => onToggle!(),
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
    );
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
    return switch (ref.watch(stationSuggestionsProvider(query))) {
      AsyncData(:final value) when value.isEmpty => Padding(
        padding: const EdgeInsets.all(Space.l),
        child: Text(l10n.stationSearchEmpty),
      ),
      AsyncData(:final value) => Column(
        children: [
          for (final station in value)
            _StationTile(station: station, selected: isSelected(station.stationId), onToggle: () => onToggle(station)),
        ],
      ),
      AsyncError(:final error) => ApiErrorView(
        error: error,
        onRetry: () => ref.invalidate(stationSuggestionsProvider(query)),
      ),
      _ => const Padding(padding: EdgeInsets.all(Space.l), child: Loading()),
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
