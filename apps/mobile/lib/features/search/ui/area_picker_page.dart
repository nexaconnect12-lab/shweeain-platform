import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api/api_error_view.dart';
import '../../../core/design/tokens.dart';
import '../../../core/widgets/fit_text.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../data/search_filter.dart';
import '../data/search_models.dart';
import '../state/search_state.dart';

/// Choose regions and towns. A region includes all its towns, so choosing it replaces the towns chosen in it. A room
/// matches when it is near a chosen station or in a chosen area (Q-6). Changes apply on Done, as for stations.
///
/// With [selection] the page edits that choice instead of the search filter and returns the result to the caller
/// (Room Wanted requests), within [max].
class AreaPickerPage extends ConsumerStatefulWidget {
  const AreaPickerPage({super.key, this.selection, this.max = SearchOptions.maxAreas});

  final Set<SelectedArea>? selection;
  final int max;

  @override
  ConsumerState<AreaPickerPage> createState() => _AreaPickerPageState();
}

class _AreaPickerPageState extends ConsumerState<AreaPickerPage> {
  late Set<SelectedArea> _areas = {...widget.selection ?? ref.read(searchFilterProvider).areas};

  bool _has(AreaOption area) => _areas.any((a) => a.id == area.id);

  void _toggle(AreaOption area, List<AreaOption> towns) {
    if (_has(area)) {
      setState(() => _areas = {..._areas}..removeWhere((a) => a.id == area.id));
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

    setState(() => _areas = next);
  }

  void _done() {
    if (widget.selection == null) {
      ref.read(searchFilterProvider.notifier).update((f) => f.copyWith(areas: _areas));
    }

    Navigator.of(context).pop(_areas);
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final areas = ref.watch(areasProvider);
    return Scaffold(
      appBar: AppBar(
        title: FitText(l10n.areaPickerTitle),
        actions: [TextButton(onPressed: areas.hasValue ? _done : null, child: Text(l10n.stationPickerDone))],
      ),
      body: switch (areas) {
        AsyncData(:final value) => ListView(
          padding: const EdgeInsets.only(bottom: Space.xl),
          children: [
            Padding(
              padding: const EdgeInsets.all(Space.l),
              child: Text(value.isEmpty ? l10n.areaPickerEmpty : l10n.areaPickerHint),
            ),
            for (final region in value.where((a) => a.parentId == null))
              ..._region(l10n, region, [...value.where((a) => a.parentId == region.id)]),
          ],
        ),
        AsyncError(:final error) => ApiErrorView(error: error, onRetry: () => ref.invalidate(areasProvider)),
        _ => const Center(child: CircularProgressIndicator()),
      },
    );
  }

  List<Widget> _region(AppLocalizations l10n, AreaOption region, List<AreaOption> towns) {
    final language = Localizations.localeOf(context).languageCode;
    final whole = _has(region);
    return [
      CheckboxListTile(
        value: whole,
        onChanged: (_) => _toggle(region, towns),
        title: Text(region.label(language), style: Theme.of(context).textTheme.titleMedium),
      ),
      for (final town in towns)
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
