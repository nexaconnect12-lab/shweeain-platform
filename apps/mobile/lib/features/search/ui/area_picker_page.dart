import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api/api_error_view.dart';
import '../../../core/design/tokens.dart';
import '../../../core/widgets/fit_text.dart';
import '../../../core/widgets/loading.dart';
import '../../../core/widgets/page_scaffold.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../data/search_filter.dart';
import '../data/search_models.dart';
import '../state/search_state.dart';

/// Choose regions and towns outside the search (Room Wanted requests); returns the choice to the caller.
class AreaPickerPage extends StatefulWidget {
  const AreaPickerPage({super.key, required this.selection, this.max = SearchOptions.maxAreas});

  final Set<SelectedArea> selection;
  final int max;

  @override
  State<AreaPickerPage> createState() => _AreaPickerPageState();
}

class _AreaPickerPageState extends State<AreaPickerPage> {
  late Set<SelectedArea> _areas = widget.selection;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return PageScaffold(
      appBar: AppBar(
        title: FitText(l10n.areaPickerTitle),
        actions: [
          TextButton(onPressed: () => Navigator.of(context).pop(_areas), child: FitText(l10n.stationPickerDone)),
        ],
      ),
      body: AreaPicker(initial: widget.selection, max: widget.max, onChanged: (areas) => _areas = areas),
    );
  }
}

/// Regions and towns, narrowed by name. A region includes all its towns, so choosing it replaces the towns chosen in
/// it. A room matches when it is near a chosen station or in a chosen area (Q-6).
class AreaPicker extends ConsumerStatefulWidget {
  const AreaPicker({super.key, required this.initial, required this.onChanged, this.max = SearchOptions.maxAreas});

  final Set<SelectedArea> initial;
  final ValueChanged<Set<SelectedArea>> onChanged;
  final int max;

  @override
  ConsumerState<AreaPicker> createState() => _AreaPickerState();
}

class _AreaPickerState extends ConsumerState<AreaPicker> {
  late Set<SelectedArea> _areas = {...widget.initial};
  String _query = '';

  bool _has(AreaOption area) => _areas.any((a) => a.id == area.id);

  bool _matches(AreaOption area) =>
      _query.isEmpty || [area.name.en, area.name.my].any((name) => name?.toLowerCase().contains(_query) ?? false);

  void _set(Set<SelectedArea> areas) {
    setState(() => _areas = areas);
    widget.onChanged(areas);
  }

  void _toggle(AreaOption area, List<AreaOption> towns) {
    if (_has(area)) {
      _set({..._areas}..removeWhere((a) => a.id == area.id));
      return;
    }

    final inside = {for (final town in towns) town.id};
    final next = {
      ..._areas.where((a) => !inside.contains(a.id)),
      SelectedArea(id: area.id, nameEn: area.name.en, nameMy: area.name.my),
    };
    if (next.length > widget.max) {
      ScaffoldMessenger.of(context)
        ..hideCurrentSnackBar()
        ..showSnackBar(SnackBar(content: Text(AppLocalizations.of(context).areaLimit(widget.max))));
      return;
    }

    _set(next);
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return switch (ref.watch(areasProvider)) {
      AsyncData(:final value) when value.isEmpty => Padding(
        padding: const EdgeInsets.all(Space.l),
        child: Text(l10n.areaPickerEmpty),
      ),
      AsyncData(:final value) => _list(l10n, value),
      AsyncError(:final error) => ApiErrorView(error: error, onRetry: () => ref.invalidate(areasProvider)),
      _ => const Loading(),
    };
  }

  Widget _list(AppLocalizations l10n, List<AreaOption> all) {
    final rows = [
      for (final region in all.where((a) => a.parentId == null))
        ..._region(l10n, region, [...all.where((a) => a.parentId == region.id)]),
    ];
    return ListView(
      keyboardDismissBehavior: ScrollViewKeyboardDismissBehavior.onDrag,
      padding: const EdgeInsets.only(bottom: Space.xl),
      children: [
        Padding(
          padding: const EdgeInsets.fromLTRB(Space.l, Space.l, Space.l, Space.s),
          child: TextField(
            maxLength: 40,
            textInputAction: TextInputAction.search,
            onChanged: (text) => setState(() => _query = text.trim().toLowerCase()),
            decoration: InputDecoration(
              prefixIcon: const Icon(Icons.search),
              label: FitText(l10n.areaSearchHint),
              counterText: '',
            ),
          ),
        ),
        Padding(
          padding: const EdgeInsets.symmetric(horizontal: Space.l, vertical: Space.s),
          child: Text(rows.isEmpty ? l10n.areaSearchEmpty : l10n.areaPickerHint),
        ),
        ...rows,
      ],
    );
  }

  List<Widget> _region(AppLocalizations l10n, AreaOption region, List<AreaOption> towns) {
    final language = Localizations.localeOf(context).languageCode;
    final whole = _has(region);
    // A region found by its name shows all its towns; otherwise only the towns found, under their region.
    final shown = _matches(region) ? towns : [...towns.where(_matches)];
    if (shown.isEmpty && !_matches(region)) {
      return const [];
    }

    return [
      CheckboxListTile(
        value: whole,
        onChanged: (_) => _toggle(region, towns),
        title: Text(region.label(language), style: Theme.of(context).textTheme.titleMedium),
      ),
      for (final town in shown)
        CheckboxListTile(
          contentPadding: const EdgeInsetsDirectional.only(start: Space.xl, end: Space.l),
          value: whole || _has(town),
          onChanged: whole ? null : (_) => _toggle(town, const []),
          title: Text(town.label(language)),
          subtitle: whole ? Text(l10n.areaIncluded) : null,
        ),
    ];
  }
}
