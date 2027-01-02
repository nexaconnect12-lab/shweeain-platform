import 'dart:async';

import 'package:flutter/services.dart' show FilteringTextInputFormatter, LengthLimitingTextInputFormatter;
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/design/tokens.dart';
import '../../../core/format/formatters.dart';
import '../../../core/widgets/above_keyboard.dart';
import '../../../core/widgets/choice_dropdown.dart';
import '../../../core/widgets/fit_text.dart';
import '../../../core/widgets/page_scaffold.dart';
import '../../../core/widgets/price_label.dart';
import '../../../core/widgets/selectable_chips.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../amenities/amenity_widgets.dart';
import '../data/search_filter.dart';
import '../data/search_models.dart';
import '../data/search_repository.dart' show searchCurrency;
import '../state/search_state.dart';
import 'search_labels.dart';

/// The filters. Edits a draft; "Show N rooms" applies it, closing the page discards it.
class FiltersPage extends ConsumerStatefulWidget {
  const FiltersPage({super.key});

  /// The count is requested once the person pauses.
  static const countDelay = Duration(milliseconds: 400);

  /// How far ahead a move-in date can be chosen.
  static const moveInDaysAhead = 365;

  @override
  ConsumerState<FiltersPage> createState() => _FiltersPageState();
}

class _FiltersPageState extends ConsumerState<FiltersPage> {
  late SearchFilter _draft;
  late SearchFilter _counted;
  Timer? _countTimer;
  late final TextEditingController _words;
  late final TextEditingController _min;
  late final TextEditingController _max;
  late final TextEditingController _deposit;

  @override
  void initState() {
    super.initState();
    _draft = ref.read(searchFilterProvider);
    _counted = _draft;
    _words = TextEditingController(text: _draft.keywords ?? '');
    _min = TextEditingController(text: _draft.priceMin?.toString() ?? '');
    _max = TextEditingController(text: _draft.priceMax?.toString() ?? '');
    _deposit = TextEditingController(text: _draft.maxDeposit?.toString() ?? '');
  }

  @override
  void dispose() {
    _countTimer?.cancel();
    _words.dispose();
    _min.dispose();
    _max.dispose();
    _deposit.dispose();
    super.dispose();
  }

  bool get _rangeInvalid => _draft.priceMin != null && _draft.priceMax != null && _draft.priceMin! > _draft.priceMax!;

  void _change(SearchFilter Function(SearchFilter draft) change) {
    setState(() => _draft = change(_draft));
    _countTimer?.cancel();
    if (!_rangeInvalid) {
      _countTimer = Timer(FiltersPage.countDelay, () => setState(() => _counted = _draft));
    }
  }

  static int? _amount(String text) => text.isEmpty ? null : int.tryParse(text);

  void _reset() {
    _words.clear();
    _min.clear();
    _max.clear();
    _deposit.clear();
    _change((d) => d.clearedFilters());
  }

  void _apply() {
    ref.read(searchFilterProvider.notifier).apply(_draft);
    Navigator.of(context).pop();
  }

  Future<void> _pickMoveIn() async {
    final today = DateUtils.dateOnly(DateTime.now());
    final picked = await showDatePicker(
      context: context,
      // A date chosen earlier may have passed while the app stayed open.
      initialDate: _draft.moveIn == null || _draft.moveIn!.isBefore(today) ? today : _draft.moveIn!,
      firstDate: today,
      lastDate: today.add(const Duration(days: FiltersPage.moveInDaysAhead)),
    );
    if (picked != null) {
      _change((d) => d.copyWith(moveIn: () => picked));
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final localeName = Localizations.localeOf(context).toLanguageTag();
    final digitsOnly = [FilteringTextInputFormatter.digitsOnly, LengthLimitingTextInputFormatter(6)];
    final currency = Formatters.currencySymbol(searchCurrency);

    final separator = Localizations.localeOf(context).languageCode == 'my' ? '\u104A ' : ', ';
    String? names(Iterable<String?> values) => values.nonNulls.isEmpty ? null : values.nonNulls.join(separator);

    String? rule(String title, Set<String> chosen) =>
        chosen.isEmpty ? null : '$title: ${chosen.map((v) => SearchLabels.policy(l10n, v)).nonNulls.join(' / ')}';

    return PageScaffold(
      appBar: AppBar(
        title: FitText(l10n.searchFilters),
        actions: [TextButton(onPressed: _reset, child: FitText(l10n.filtersReset))],
      ),
      // Not a lazy list: a group scrolled out of sight must stay open.
      body: SingleChildScrollView(
        keyboardDismissBehavior: ScrollViewKeyboardDismissBehavior.onDrag,
        padding: const EdgeInsets.only(bottom: Space.l),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Padding(
              padding: const EdgeInsets.all(Space.l),
              child: Text(l10n.filtersUnknownNote, style: theme.textTheme.bodyMedium),
            ),
            Padding(
              padding: const EdgeInsets.fromLTRB(Space.l, 0, Space.l, Space.l),
              child: TextField(
                controller: _words,
                textInputAction: TextInputAction.search,
                inputFormatters: [LengthLimitingTextInputFormatter(SearchOptions.maxKeywordLength)],
                decoration: InputDecoration(
                  label: FitText(l10n.filterWords),
                  prefixIcon: const Icon(Icons.search),
                  helperText: l10n.filterWordsHint,
                  helperMaxLines: 8,
                ),
                onChanged: (text) => _change((d) => d.copyWith(keywords: () => SearchFilter.words(text))),
              ),
            ),
            _Group(
              title: l10n.filterPrice,
              summary: SearchLabels.price(l10n, _draft),
              open: true,
              children: [
                Text(l10n.filterPriceBasisHelp, style: theme.textTheme.bodySmall),
                const SizedBox(height: Space.s),
                Wrap(
                  spacing: Space.s,
                  runSpacing: Space.s,
                  children: [
                    ChoiceChip(
                      label: Text(l10n.filterPriceAny),
                      selected: _draft.priceBasis == null,
                      onSelected: (_) {
                        _min.clear();
                        _max.clear();
                        _change((d) => d.copyWith(priceBasis: () => null, priceMin: () => null, priceMax: () => null));
                      },
                    ),
                    for (final basis in PriceBasis.values)
                      ChoiceChip(
                        label: Text(basis.label(l10n)),
                        selected: _draft.priceBasis == basis,
                        onSelected: (_) => _change((d) => d.copyWith(priceBasis: () => basis)),
                      ),
                  ],
                ),
                if (_draft.priceBasis != null) ...[
                  const SizedBox(height: Space.m),
                  Row(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Expanded(
                        child: TextField(
                          controller: _min,
                          keyboardType: TextInputType.number,
                          inputFormatters: digitsOnly,
                          decoration: InputDecoration(
                            label: FitText(l10n.filterPriceMin),
                            prefixText: currency,
                            helperText: l10n.filterWholeDollars,
                          ),
                          onChanged: (text) => _change((d) => d.copyWith(priceMin: () => _amount(text))),
                        ),
                      ),
                      const SizedBox(width: Space.m),
                      Expanded(
                        child: TextField(
                          controller: _max,
                          keyboardType: TextInputType.number,
                          inputFormatters: digitsOnly,
                          decoration: InputDecoration(
                            label: FitText(l10n.filterPriceMax),
                            prefixText: currency,
                            errorText: _rangeInvalid ? l10n.filterMinAboveMax : null,
                          ),
                          onChanged: (text) => _change((d) => d.copyWith(priceMax: () => _amount(text))),
                        ),
                      ),
                    ],
                  ),
                ],
              ],
            ),
            _Group(
              title: l10n.filterDepositAndFee,
              summary: names([
                if (_draft.maxDeposit != null)
                  l10n.priceUpTo(Formatters.money(_draft.maxDeposit!, currency: searchCurrency)),
                if (_draft.noAgentFee) l10n.filterNoAgentFee,
              ]),
              children: [
                TextField(
                  controller: _deposit,
                  keyboardType: TextInputType.number,
                  inputFormatters: digitsOnly,
                  decoration: InputDecoration(
                    label: FitText(l10n.filterMaxDeposit),
                    prefixText: currency,
                    helperText: l10n.filterWholeDollars,
                  ),
                  onChanged: (text) => _change((d) => d.copyWith(maxDeposit: () => _amount(text))),
                ),
                SwitchListTile.adaptive(
                  contentPadding: EdgeInsets.zero,
                  title: Text(l10n.filterNoAgentFee),
                  value: _draft.noAgentFee,
                  onChanged: (value) => _change((d) => d.copyWith(noAgentFee: value)),
                ),
              ],
            ),
            _Group(
              title: l10n.factRoomType,
              summary: names(_draft.roomTypes.map((v) => SearchLabels.roomType(l10n, v))),
              open: true,
              children: [
                SelectableChips<String>(
                  options: SearchOptions.roomTypes,
                  selected: _draft.roomTypes,
                  labelOf: (value) => SearchLabels.roomType(l10n, value)!,
                  onChanged: (values) => _change((d) => d.copyWith(roomTypes: values)),
                ),
              ],
            ),
            _Group(
              title: l10n.forGenderLabel,
              summary: names([if (_draft.forGender case final gender?) SearchLabels.gender(l10n, gender)]),
              open: true, // people overlooked it further down
              children: [
                Wrap(
                  spacing: Space.s,
                  runSpacing: Space.s,
                  children: [
                    for (final value in [null, ...SearchOptions.genders])
                      ChoiceChip(
                        label: Text(value == null ? l10n.wantedAny : SearchLabels.gender(l10n, value)!),
                        selected: _draft.forGender == value,
                        onSelected: (_) => _change((d) => d.copyWith(forGender: () => value)),
                      ),
                  ],
                ),
                const SizedBox(height: Space.s),
                Text(l10n.filterForGenderHint, style: Theme.of(context).textTheme.bodySmall),
              ],
            ),
            _Group(
              title: l10n.factBathroom,
              summary: names(_draft.bathrooms.map((v) => SearchLabels.bathroom(l10n, v))),
              children: [
                SelectableChips<String>(
                  options: SearchOptions.bathrooms,
                  selected: _draft.bathrooms,
                  labelOf: (value) => SearchLabels.bathroom(l10n, value)!,
                  onChanged: (values) => _change((d) => d.copyWith(bathrooms: values)),
                ),
              ],
            ),
            _Group(
              title: l10n.factFurnishing,
              summary: names(_draft.furnishing.map((v) => SearchLabels.furnishing(l10n, v))),
              children: [
                SelectableChips<String>(
                  options: SearchOptions.furnishing,
                  selected: _draft.furnishing,
                  labelOf: (value) => SearchLabels.furnishing(l10n, value)!,
                  onChanged: (values) => _change((d) => d.copyWith(furnishing: values)),
                ),
              ],
            ),
            _Group(
              title: l10n.factBed,
              summary: names(_draft.beds.map((v) => SearchLabels.bed(l10n, v))),
              children: [
                SelectableChips<String>(
                  options: SearchOptions.beds,
                  selected: _draft.beds,
                  labelOf: (value) => SearchLabels.bed(l10n, value)!,
                  onChanged: (values) => _change((d) => d.copyWith(beds: values)),
                ),
              ],
            ),
            _Group(
              title: l10n.filterArrangement,
              summary: names(_draft.arrangements.map((v) => SearchLabels.arrangement(l10n, v))),
              children: [
                SelectableChips<String>(
                  options: SearchOptions.arrangements,
                  selected: _draft.arrangements,
                  labelOf: (value) => SearchLabels.arrangement(l10n, value)!,
                  onChanged: (values) => _change((d) => d.copyWith(arrangements: values)),
                ),
              ],
            ),
            _Group(
              title: l10n.filterPeople,
              summary: names([
                if (_draft.groupSize != null) '${l10n.wantedPeopleLabel}: ${l10n.wantedPeople(_draft.groupSize!)}',
                if (_draft.maxSharing != null)
                  '${l10n.wantedMaxSharingLabel}: ${l10n.wantedPeople(_draft.maxSharing!)}',
                if (_draft.couplesWelcome) l10n.filterCouples,
              ]),
              children: [
                _Label(l10n.wantedPeopleLabel),
                ChoiceDropdown<int?>(
                  value: _draft.groupSize,
                  onChanged: (value) => _change((d) => d.copyWith(groupSize: () => value)),
                  items: [
                    (null, l10n.wantedAny),
                    for (var n = 1; n <= SearchOptions.maxPeople; n++) (n, l10n.wantedPeople(n)),
                  ],
                ),
                _Label(l10n.wantedMaxSharingLabel),
                ChoiceDropdown<int?>(
                  value: _draft.maxSharing,
                  onChanged: (value) => _change((d) => d.copyWith(maxSharing: () => value)),
                  items: [
                    (null, l10n.wantedAny),
                    for (var n = 1; n <= SearchOptions.maxPeople; n++) (n, l10n.wantedPeople(n)),
                  ],
                ),
                SwitchListTile.adaptive(
                  contentPadding: EdgeInsets.zero,
                  title: Text(l10n.filterCouples),
                  value: _draft.couplesWelcome,
                  onChanged: (value) => _change((d) => d.copyWith(couplesWelcome: value)),
                ),
              ],
            ),
            _Group(
              title: l10n.filterPropertyType,
              summary: names(_draft.propertyTypes.map((v) => SearchLabels.propertyType(l10n, v))),
              children: [
                SelectableChips<String>(
                  options: SearchOptions.propertyTypes,
                  selected: _draft.propertyTypes,
                  labelOf: (value) => SearchLabels.propertyType(l10n, value)!,
                  onChanged: (values) => _change((d) => d.copyWith(propertyTypes: values)),
                ),
              ],
            ),
            _Group(
              title: l10n.factCooking,
              summary: names(_draft.cooking.map((v) => SearchLabels.cooking(l10n, v))),
              children: [
                SelectableChips<String>(
                  options: SearchOptions.cooking,
                  selected: _draft.cooking,
                  labelOf: (value) => SearchLabels.cooking(l10n, value)!,
                  onChanged: (values) => _change((d) => d.copyWith(cooking: values)),
                ),
              ],
            ),
            _Group(
              title: l10n.detailRules,
              summary: names([
                rule(l10n.factSmoking, _draft.smoking),
                rule(l10n.factVisitors, _draft.visitors),
                rule(l10n.factPets, _draft.pets),
                if (_draft.ownerStaying case final staying?)
                  '${l10n.factOwnerStaying}: ${SearchLabels.yesNo(l10n, staying)}',
              ]),
              children: [
                _Label(l10n.factSmoking),
                SelectableChips<String>(
                  options: SearchOptions.houseRules,
                  selected: _draft.smoking,
                  labelOf: (value) => SearchLabels.policy(l10n, value)!,
                  onChanged: (values) => _change((d) => d.copyWith(smoking: values)),
                ),
                _Label(l10n.factVisitors),
                SelectableChips<String>(
                  options: SearchOptions.houseRules,
                  selected: _draft.visitors,
                  labelOf: (value) => SearchLabels.policy(l10n, value)!,
                  onChanged: (values) => _change((d) => d.copyWith(visitors: values)),
                ),
                _Label(l10n.factPets),
                SelectableChips<String>(
                  options: SearchOptions.houseRules,
                  selected: _draft.pets,
                  labelOf: (value) => SearchLabels.policy(l10n, value)!,
                  onChanged: (values) => _change((d) => d.copyWith(pets: values)),
                ),
                _Label(l10n.factOwnerStaying),
                Wrap(
                  spacing: Space.s,
                  runSpacing: Space.s,
                  children: [
                    for (final value in [null, ...SearchOptions.yesNo])
                      ChoiceChip(
                        label: Text(value == null ? l10n.wantedAny : SearchLabels.yesNo(l10n, value)!),
                        selected: _draft.ownerStaying == value,
                        onSelected: (_) => _change((d) => d.copyWith(ownerStaying: () => value)),
                      ),
                  ],
                ),
              ],
            ),
            _Group(
              title: l10n.wizardStepAmenities,
              summary: _draft.amenities.isEmpty ? null : l10n.filterChosenCount(_draft.amenities.length),
              children: [
                Text(l10n.amenitiesFilterHelp, style: theme.textTheme.bodySmall),
                AmenityPicker(
                  selected: _draft.amenities,
                  max: SearchOptions.maxAmenities,
                  onChanged: (values) => _change((d) => d.copyWith(amenities: values)),
                ),
              ],
            ),
            _Group(
              title: l10n.filterMoveIn,
              summary: _draft.moveIn == null ? null : Formatters.date(_draft.moveIn!, localeName),
              children: [
                Wrap(
                  spacing: Space.s,
                  runSpacing: Space.s,
                  crossAxisAlignment: WrapCrossAlignment.center,
                  children: [
                    OutlinedButton.icon(
                      onPressed: _pickMoveIn,
                      icon: const Icon(Icons.event),
                      label: Text(
                        _draft.moveIn == null ? l10n.filterMoveInChoose : Formatters.date(_draft.moveIn!, localeName),
                      ),
                    ),
                    if (_draft.moveIn != null)
                      TextButton(
                        onPressed: () => _change((d) => d.copyWith(moveIn: () => null)),
                        child: Text(l10n.filterMoveInAny),
                      ),
                  ],
                ),
              ],
            ),
            _Group(
              title: l10n.filterAdvertiser,
              summary: names([
                for (final type in _draft.advertiserTypes) SearchLabels.advertiserType(l10n, type),
                if (_draft.contactVerified) l10n.badgeContactVerified,
                if (_draft.hasPhotos) l10n.filterHasPhotos,
              ]),
              children: [
                SelectableChips<String>(
                  options: SearchOptions.advertiserTypes,
                  selected: _draft.advertiserTypes,
                  labelOf: (value) => SearchLabels.advertiserType(l10n, value),
                  onChanged: (values) => _change((d) => d.copyWith(advertiserTypes: values)),
                ),
                // Offered again when numbers can be checked (D-09, K-79); until then only to switch it off, for
                // filters saved earlier.
                if (_draft.contactVerified)
                  SwitchListTile.adaptive(
                    contentPadding: EdgeInsets.zero,
                    title: Text(l10n.badgeContactVerified),
                    value: _draft.contactVerified,
                    onChanged: (value) => _change((d) => d.copyWith(contactVerified: value)),
                  ),
                SwitchListTile.adaptive(
                  contentPadding: EdgeInsets.zero,
                  title: Text(l10n.filterHasPhotos),
                  value: _draft.hasPhotos,
                  onChanged: (value) => _change((d) => d.copyWith(hasPhotos: value)),
                ),
              ],
            ),
          ],
        ),
      ),
      bottomNavigationBar: AboveKeyboard(
        child: SafeArea(
          child: Padding(
            padding: const EdgeInsets.all(Space.l),
            child: ShowRoomsButton(filter: _counted, enabled: !_rangeInvalid, onPressed: _apply),
          ),
        ),
      ),
    );
  }
}

/// A group of filters that opens and closes. One in use is ticked and says what was chosen; it starts open, as do the
/// most important ones ([open]).
class _Group extends StatelessWidget {
  const _Group({required this.title, required this.summary, required this.children, this.open = false});

  final String title;

  /// What is chosen; null when nothing is.
  final String? summary;
  final bool open;
  final List<Widget> children;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final summary = this.summary;
    return ExpansionTile(
      initiallyExpanded: open || summary != null,
      shape: Border(bottom: BorderSide(color: theme.colorScheme.outlineVariant)),
      collapsedShape: Border(bottom: BorderSide(color: theme.colorScheme.outlineVariant)),
      title: Row(
        spacing: Space.s,
        children: [
          Flexible(
            child: Semantics(header: true, child: Text(title, style: theme.textTheme.titleMedium)),
          ),
          if (summary != null) Icon(Icons.check_circle, size: Sizes.iconM - 4, color: theme.colorScheme.primary),
        ],
      ),
      subtitle: summary == null ? null : Text(summary),
      childrenPadding: const EdgeInsets.fromLTRB(Space.l, 0, Space.l, Space.l),
      expandedAlignment: Alignment.topLeft,
      expandedCrossAxisAlignment: CrossAxisAlignment.start,
      children: children,
    );
  }
}

/// The name of one question in a group with several.
class _Label extends StatelessWidget {
  const _Label(this.text);

  final String text;

  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.only(top: Space.m, bottom: Space.s),
    child: Text(text, style: Theme.of(context).textTheme.titleSmall),
  );
}

/// "Show 12 rooms" once the count is known; "Show rooms" while counting or when counting failed (the search itself
/// reports errors).
class ShowRoomsButton extends ConsumerWidget {
  const ShowRoomsButton({super.key, required this.filter, required this.enabled, required this.onPressed});

  final SearchFilter filter;
  final bool enabled;
  final VoidCallback onPressed;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final count = enabled ? ref.watch(searchCountProvider(filter)).value : null;
    return FilledButton(
      onPressed: enabled ? onPressed : null,
      child: Semantics(
        // The number changes while somebody chooses elsewhere on the page.
        liveRegion: count != null,
        child: Text(count == null ? l10n.filtersShow : l10n.filtersShowCount(count)),
      ),
    );
  }
}
