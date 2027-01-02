import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api/api_error_view.dart';
import '../../../core/design/tokens.dart';
import '../../../core/format/formatters.dart';
import '../../../core/routing/app_routes.dart';
import '../../../core/widgets/choice_dropdown.dart';
import '../../../core/widgets/contact_channels_picker.dart';
import '../../../core/widgets/fit_text.dart';
import '../../../core/widgets/loading.dart';
import '../../../core/widgets/page_scaffold.dart';
import '../../../core/widgets/price_label.dart';
import '../../../core/widgets/selectable_chips.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../amenities/amenity_widgets.dart';
import '../../my_ads/state/my_ads_state.dart';
import '../../search/data/search_filter.dart';
import '../../search/data/search_models.dart';
import '../../search/ui/area_picker_page.dart';
import '../../search/ui/search_labels.dart';
import '../../search/ui/station_picker_page.dart';
import '../data/wanted_models.dart';
import '../data/wanted_repository.dart';
import '../state/wanted_state.dart';
import 'wanted_labels.dart';

/// Post or change a request (FR-WNT-01, FR-RMT-01). Every searchable value is a structured field; lifestyle items
/// come from reference data and never include protected attributes (C-12). The text is screened by the server like
/// listing text, and a request with contact details waits for a moderator.
class WantedFormPage extends ConsumerStatefulWidget {
  const WantedFormPage({super.key}) : id = null;

  const WantedFormPage.edit({super.key, required String this.id});

  final String? id;

  @override
  ConsumerState<WantedFormPage> createState() => _WantedFormPageState();
}

class _WantedFormPageState extends ConsumerState<WantedFormPage> {
  static const _flexibleChoices = [0, 7, 14, 30];
  static const _leaseChoices = [3, 6, 12, 24];

  final _budget = TextEditingController();
  final _deposit = TextEditingController();
  final _descriptionMy = TextEditingController();
  final _descriptionEn = TextEditingController();

  bool _loaded = false;
  bool _busy = false;
  int? _version;
  WantedKind _kind = WantedKind.roomWanted;
  String? _listingId;
  Set<SelectedStation> _stations = {};
  Set<SelectedArea> _areas = {};
  Set<String> _lines = {};
  int? _distance;
  PriceBasis _basis = PriceBasis.perPerson;
  Set<String> _roomTypes = {};
  Set<String> _arrangements = {};
  Set<String> _propertyTypes = {};
  Set<String> _cooking = {};
  Set<int> _amenities = {};
  int _groupSize = 1;
  int? _maxSharing;
  DateTime _moveIn = DateUtils.dateOnly(DateTime.now()).add(const Duration(days: 14));
  int _flexibleDays = 7;
  int? _leaseMonths;
  Set<String> _aboutMe = {};
  Set<String> _lookingFor = {};
  Set<String> _channels = {'in_app_chat'};
  String? _error;

  bool get _editing => widget.id != null;

  @override
  void initState() {
    super.initState();
    _loaded = !_editing;
    if (_editing) {
      // Fill the fields once, when the ad arrives, outside build (code review L8).
      ref.listenManual(myWantedAdProvider(widget.id!), (_, next) {
        if (next case AsyncData(:final value) when !_loaded) {
          setState(() => _load(value));
        }
      }, fireImmediately: true);
    }
  }

  @override
  void dispose() {
    _budget.dispose();
    _deposit.dispose();
    _descriptionMy.dispose();
    _descriptionEn.dispose();
    super.dispose();
  }

  void _load(MyWantedAd mine) {
    final ad = mine.ad;
    final c = ad.criteria;
    _version = mine.version;
    _kind = ad.kind;
    _listingId = ad.linkedListingId;
    if (c != null) {
      _areas = {...c.areas};
      _stations = {for (final s in c.stations) SelectedStation(id: s.id, nameEn: s.nameEn, nameMy: s.nameMy)};
      _lines = {...c.lineCodes};
      _distance = c.maxDistanceM;
      _budget.text = Formatters.decimal(c.budgetMax).replaceAll(',', '');
      _basis = c.basis;
      _deposit.text = c.maxDeposit == null ? '' : Formatters.decimal(c.maxDeposit!).replaceAll(',', '');
      _roomTypes = {...c.roomTypes};
      _arrangements = {...c.arrangements};
      _propertyTypes = {...c.propertyTypes};
      _cooking = {...c.cooking};
      _amenities = {...c.preferredAmenities};
      _groupSize = c.groupSize;
      _maxSharing = c.maxSharing;
      _moveIn = c.moveIn;
      _flexibleDays = c.flexibleDays;
      _leaseMonths = c.leaseMonths;
    }

    _aboutMe = {...ad.aboutMe};
    _lookingFor = {...ad.lookingFor};
    _descriptionMy.text = ad.descriptionMy ?? '';
    _descriptionEn.text = ad.descriptionEn ?? '';
    _channels = {'in_app_chat', ...ad.contactChannels};
    _loaded = true;
  }

  Future<void> _pickStations() async {
    final result = await Navigator.of(context).push<StationSelection>(
      MaterialPageRoute(
        fullscreenDialog: true,
        builder: (_) => StationPickerPage(
          selection: StationSelection(stations: _stations, lines: _lines),
          maxStations: WantedOptions.maxStations,
          maxLines: WantedOptions.maxLines,
        ),
      ),
    );
    if (result != null) {
      setState(() {
        _stations = result.stations;
        _lines = result.lines;
        if (_stations.isEmpty && _lines.isEmpty) {
          _distance = null;
        }
      });
    }
  }

  Future<void> _pickAreas() async {
    final result = await Navigator.of(context).push<Set<SelectedArea>>(
      MaterialPageRoute(
        fullscreenDialog: true,
        builder: (_) => AreaPickerPage(selection: _areas, max: WantedOptions.maxAreas),
      ),
    );
    if (result != null) {
      setState(() => _areas = result);
    }
  }

  Future<void> _pickMoveIn() async {
    final today = DateUtils.dateOnly(DateTime.now());
    final picked = await showDatePicker(
      context: context,
      initialDate: _moveIn.isBefore(today) ? today : _moveIn,
      firstDate: today,
      lastDate: today.add(const Duration(days: 365)),
    );
    if (picked != null) {
      setState(() => _moveIn = picked);
    }
  }

  /// Checks what the server would refuse anyway, so the person sees it next to the field.
  String? _validate(AppLocalizations l10n) {
    if (_kind.isDemand) {
      final budget = num.tryParse(_budget.text.trim());
      if (budget == null || budget <= 0 || budget > 100000) {
        return l10n.wantedBudgetInvalid;
      }

      if (_deposit.text.trim().isNotEmpty && num.tryParse(_deposit.text.trim()) == null) {
        return l10n.wantedDepositInvalid;
      }
    } else if (_listingId == null) {
      return l10n.wantedListingInvalid;
    }

    if (_descriptionMy.text.trim().isEmpty && _descriptionEn.text.trim().isEmpty) {
      return l10n.wantedDescriptionRequired;
    }

    return null;
  }

  WantedInput _input() => WantedInput(
    kind: _kind,
    criteria: _kind.isDemand
        ? WantedCriteria(
            stations: [
              for (final s in _stations) WantedStation(id: s.id, nameEn: s.nameEn ?? '#${s.id}', nameMy: s.nameMy),
            ],
            lineCodes: [..._lines],
            maxDistanceM: _distance,
            areas: [..._areas],
            budgetMax: num.parse(_budget.text.trim()),
            basis: _basis,
            maxDeposit: num.tryParse(_deposit.text.trim()),
            roomTypes: [..._roomTypes],
            arrangements: [..._arrangements],
            propertyTypes: [..._propertyTypes],
            cooking: [..._cooking],
            groupSize: _kind == WantedKind.groupSeeking ? _groupSize.clamp(2, WantedOptions.maxPeople) : _groupSize,
            maxSharing: _maxSharing,
            moveIn: _moveIn,
            flexibleDays: _flexibleDays,
            leaseMonths: _leaseMonths,
            preferredAmenities: _amenities,
          )
        : null,
    linkedListingId: _kind.isDemand ? null : _listingId,
    aboutMe: [..._aboutMe],
    lookingFor: [..._lookingFor],
    descriptionMy: _descriptionMy.text,
    descriptionEn: _descriptionEn.text,
    contactChannels: [
      for (final c in WantedOptions.channels)
        if (_channels.contains(c)) c,
    ],
  );

  Future<void> _submit() async {
    final l10n = AppLocalizations.of(context);
    final problem = _validate(l10n);
    setState(() => _error = problem);
    if (problem != null) {
      return;
    }

    setState(() => _busy = true);
    try {
      final repository = ref.read(wantedRepositoryProvider);
      final MyWantedAd saved;
      var held = false;
      if (_editing) {
        final (ad, heldForReview) = await repository.edit(widget.id!, _version!, _input());
        saved = ad;
        held = heldForReview;
      } else {
        saved = await repository.post(_input());
        held = saved.state == 'pending_review';
      }

      refreshMyWanted(ref, saved.ad.id);
      if (!mounted) {
        return;
      }

      ScaffoldMessenger.of(context)
          .showSnackBar(SnackBar(content: Text(held ? l10n.wantedHeldForReview : l10n.wantedSaved)));
      if (_editing) {
        context.pop();
      } else {
        context.pushReplacement(AppRoutes.myWantedAd(saved.ad.id));
      }
    } on Exception catch (e) {
      if (mounted) {
        setState(() => _error = WantedLabels.error(l10n, e));
      }
    } finally {
      if (mounted) {
        setState(() => _busy = false);
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final title = FitText(_editing ? l10n.wantedEditTitle : l10n.wantedNewTitle);
    if (!_loaded) {
      return switch (ref.watch(myWantedAdProvider(widget.id!))) {
        AsyncError(:final error) => PageScaffold(
          appBar: AppBar(title: title),
          body: ApiErrorView(error: error, onRetry: () => ref.invalidate(myWantedAdProvider(widget.id!))),
        ),
        _ => PageScaffold(
          appBar: AppBar(title: title),
          body: const Loading(),
        ),
      };
    }

    return _form(context, l10n, title);
  }

  Widget _form(BuildContext context, AppLocalizations l10n, Widget title) {
    final theme = Theme.of(context);
    final language = Localizations.localeOf(context).languageCode;
    final lifestyle = ref.watch(lifestyleOptionsProvider);
    Widget section(String heading, Widget child, {String? hint}) => Padding(
      padding: const EdgeInsets.only(bottom: Space.xl),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(heading, style: theme.textTheme.titleMedium),
          if (hint != null)
            Padding(
              padding: const EdgeInsets.only(top: Space.xs),
              child: Text(hint, style: theme.textTheme.bodySmall),
            ),
          const SizedBox(height: Space.s),
          child,
        ],
      ),
    );
    Widget chips(
      List<String> options,
      Set<String> selected,
      String? Function(String) label,
      ValueChanged<Set<String>> onChanged,
    ) => SelectableChips<String>(
      options: options,
      selected: selected,
      labelOf: (o) => label(o) ?? o,
      onChanged: (s) => setState(() => onChanged(s)),
    );

    final children = <Widget>[
      section(
        l10n.wantedKindLabel,
        _editing
            ? Text(WantedLabels.kind(l10n, _kind))
            : RadioGroup<WantedKind>(
                groupValue: _kind,
                onChanged: (k) => setState(() {
                  _kind = k ?? _kind;
                  // A group is at least two people, so the stepper starts there (code review L6).
                  if (_kind == WantedKind.groupSeeking && _groupSize < 2) {
                    _groupSize = 2;
                  }
                }),
                child: Column(
                  children: [
                    for (final kind in WantedKind.values)
                      RadioListTile<WantedKind>(
                        value: kind,
                        contentPadding: EdgeInsets.zero,
                        title: Text(WantedLabels.kind(l10n, kind)),
                        subtitle: Text(WantedLabels.kindHint(l10n, kind)),
                      ),
                  ],
                ),
              ),
      ),
      if (!_kind.isDemand)
        section(
          l10n.wantedListingLabel,
          _ListingChoice(selected: _listingId, onChanged: (id) => setState(() => _listingId = id)),
        ),
      if (_kind.isDemand) ...[
        section(
          l10n.wantedStationsLabel,
          Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              if (_stations.isNotEmpty || _lines.isNotEmpty)
                Text([..._stations.map((s) => s.label(language)), ..._lines.map(l10n.stationLineLabel)].join(', ')),
              OutlinedButton.icon(
                onPressed: _pickStations,
                icon: const Icon(Icons.train_outlined),
                label: Text(l10n.wantedChooseStations),
              ),
              if (_stations.isNotEmpty || _lines.isNotEmpty)
                ChoiceDropdown<int?>(
                  value: _distance,
                  onChanged: (d) => setState(() => _distance = d),
                  items: [
                    (null, l10n.wantedDistanceDefault),
                    for (final d in WantedOptions.distances) (d, SearchLabels.distance(l10n, d)),
                  ],
                ),
            ],
          ),
          hint: l10n.wantedStationsHint,
        ),
        section(
          l10n.wantedAreasLabel,
          Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              if (_areas.isNotEmpty) Text(_areas.map((a) => a.label(language)).join(', ')),
              OutlinedButton.icon(
                onPressed: _pickAreas,
                icon: const Icon(Icons.place_outlined),
                label: Text(l10n.wantedChooseAreas),
              ),
            ],
          ),
          hint: l10n.wantedAreasHint,
        ),
        section(
          l10n.wantedBudgetLabel,
          Column(
            spacing: Space.m,
            children: [
              TextField(
                key: const Key('wantedBudget'),
                controller: _budget,
                keyboardType: const TextInputType.numberWithOptions(decimal: true),
                inputFormatters: [FilteringTextInputFormatter.allow(RegExp(r'[0-9.]'))],
                decoration: InputDecoration(
                  prefixText: Formatters.currencySymbol('SGD'),
                  label: FitText(l10n.wantedBudgetMax),
                ),
              ),
              ChoiceDropdown<PriceBasis>(
                value: _basis,
                onChanged: (b) => setState(() => _basis = b ?? _basis),
                items: [for (final b in PriceBasis.values) (b, WantedLabels.basis(l10n, b))],
              ),
            ],
          ),
          hint: l10n.filterPriceBasisHelp,
        ),
        section(
          l10n.filterMaxDeposit,
          TextField(
            controller: _deposit,
            keyboardType: const TextInputType.numberWithOptions(decimal: true),
            inputFormatters: [FilteringTextInputFormatter.allow(RegExp(r'[0-9.]'))],
            decoration: InputDecoration(
              prefixText: Formatters.currencySymbol('SGD'),
              hintText: l10n.wantedAny,
              hintMaxLines: 2,
            ),
          ),
        ),
        section(
          l10n.wantedMoveInLabel,
          Wrap(
            spacing: Space.m,
            crossAxisAlignment: WrapCrossAlignment.center,
            children: [
              OutlinedButton.icon(
                onPressed: _pickMoveIn,
                icon: const Icon(Icons.event_outlined),
                label: Text(Formatters.date(_moveIn, l10n.localeName)),
              ),
              ChoiceDropdown<int>(
                value: _flexibleDays,
                onChanged: (d) => setState(() => _flexibleDays = d ?? 0),
                items: [
                  for (final d in _flexibleChoices) (d, d == 0 ? l10n.wantedExactDate : l10n.wantedFlexibleDays(d)),
                ],
              ),
            ],
          ),
        ),
        section(
          l10n.factRoomType,
          chips(SearchOptions.roomTypes, _roomTypes, (v) => SearchLabels.roomType(l10n, v), (s) => _roomTypes = s),
        ),
        section(
          l10n.filterArrangement,
          chips(
            SearchOptions.arrangements,
            _arrangements,
            (v) => SearchLabels.arrangement(l10n, v),
            (s) => _arrangements = s,
          ),
        ),
        section(
          l10n.filterPropertyType,
          chips(
            SearchOptions.propertyTypes,
            _propertyTypes,
            (v) => SearchLabels.propertyType(l10n, v),
            (s) => _propertyTypes = s,
          ),
        ),
        section(
          l10n.factCooking,
          chips(SearchOptions.cooking, _cooking, (v) => SearchLabels.cooking(l10n, v), (s) => _cooking = s),
        ),
        section(
          l10n.wantedAmenitiesLabel,
          AmenityPicker(
            selected: _amenities,
            max: WantedOptions.maxAmenities,
            onChanged: (ids) => setState(() => _amenities = ids),
          ),
          hint: l10n.wantedAmenitiesHint,
        ),
        section(
          l10n.wantedPeopleLabel,
          Row(
            children: [
              IconButton(
                onPressed: _groupSize > (_kind == WantedKind.groupSeeking ? 2 : 1)
                    ? () => setState(() => _groupSize--)
                    : null,
                tooltip: l10n.wantedFewer,
                icon: const Icon(Icons.remove_circle_outline),
              ),
              Text(
                WantedLabels.people(
                  l10n,
                  _kind == WantedKind.groupSeeking ? _groupSize.clamp(2, WantedOptions.maxPeople) : _groupSize,
                ),
              ),
              IconButton(
                onPressed: _groupSize < WantedOptions.maxPeople ? () => setState(() => _groupSize++) : null,
                tooltip: l10n.wantedMore,
                icon: const Icon(Icons.add_circle_outline),
              ),
            ],
          ),
        ),
        section(
          l10n.wantedMaxSharingLabel,
          ChoiceDropdown<int?>(
            value: _maxSharing,
            onChanged: (v) => setState(() => _maxSharing = v),
            items: [
              (null, l10n.wantedAny),
              for (var n = 1; n <= WantedOptions.maxPeople; n++) (n, WantedLabels.people(l10n, n)),
            ],
          ),
        ),
        section(
          l10n.wantedLeaseLabel,
          ChoiceDropdown<int?>(
            value: _leaseMonths,
            onChanged: (v) => setState(() => _leaseMonths = v),
            items: [
              (null, l10n.wantedAny),
              for (final m in {..._leaseChoices, ?_leaseMonths}) (m, l10n.wantedLeaseMonths(m)),
            ],
          ),
        ),
      ],
      switch (lifestyle) {
        AsyncData(:final value) => Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            section(
              l10n.wantedAboutMeLabel,
              chips(
                [
                  for (final o in value)
                    if (o.active || _aboutMe.contains(o.key)) o.key,
                ],
                _aboutMe,
                (k) => value.firstWhere((o) => o.key == k).label(language),
                (s) => _aboutMe = s,
              ),
              hint: l10n.wantedLifestyleHint,
            ),
            section(
              l10n.wantedLookingForLabel,
              chips(
                [
                  for (final o in value)
                    if (o.active || _lookingFor.contains(o.key)) o.key,
                ],
                _lookingFor,
                (k) => value.firstWhere((o) => o.key == k).label(language),
                (s) => _lookingFor = s,
              ),
            ),
          ],
        ),
        AsyncError() => const SizedBox.shrink(),
        _ => const LinearProgressIndicator(),
      },
      section(
        l10n.wantedDescriptionLabel,
        Column(
          children: [
            TextField(
              key: const Key('wantedDescriptionMy'),
              controller: _descriptionMy,
              maxLines: 4,
              maxLength: WantedOptions.maxDescription,
              decoration: InputDecoration(label: FitText(l10n.wantedDescriptionMy)),
            ),
            TextField(
              key: const Key('wantedDescriptionEn'),
              controller: _descriptionEn,
              maxLines: 4,
              maxLength: WantedOptions.maxDescription,
              decoration: InputDecoration(label: FitText(l10n.wantedDescriptionEn)),
            ),
          ],
        ),
        hint: l10n.wantedDescriptionHint,
      ),
      section(
        l10n.wantedContactLabel,
        ContactChannelsPicker(selected: _channels, onChanged: (channels) => setState(() => _channels = {...channels})),
        hint: l10n.wantedContactNote,
      ),
      if (_error != null)
        Padding(
          padding: const EdgeInsets.only(bottom: Space.l),
          child: Text(_error!, style: theme.textTheme.bodyMedium?.copyWith(color: theme.colorScheme.error)),
        ),
      FilledButton(
        key: const Key('wantedSubmit'),
        onPressed: _busy ? null : _submit,
        child: Text(_editing ? l10n.wantedSave : l10n.wantedPost),
      ),
    ];

    return PageScaffold(
      appBar: AppBar(title: title),
      // One column rather than a lazy list: the form is short enough, and every field keeps its state while scrolling.
      body: SingleChildScrollView(
        padding: const EdgeInsets.all(Space.l),
        child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: children),
      ),
    );
  }
}

/// The owner's live listings, for an existing tenant's ad.
class _ListingChoice extends ConsumerWidget {
  const _ListingChoice({required this.selected, required this.onChanged});

  final String? selected;
  final ValueChanged<String?> onChanged;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final language = Localizations.localeOf(context).languageCode;
    return switch (ref.watch(myAdsProvider)) {
      AsyncData(:final value) when value.every((l) => !l.live) => Text(l10n.wantedNoLiveListing),
      AsyncData(:final value) => RadioGroup<String>(
        groupValue: selected,
        onChanged: onChanged,
        child: Column(
          children: [
            for (final listing in value.where((l) => l.live))
              RadioListTile<String>(
                value: listing.id,
                contentPadding: EdgeInsets.zero,
                title: Text(
                  (language == 'my' ? (listing.titleMy ?? listing.titleEn) : (listing.titleEn ?? listing.titleMy)) ??
                      l10n.myAdsTitle,
                ),
              ),
          ],
        ),
      ),
      AsyncError(:final error) => ApiErrorView(error: error, onRetry: () => ref.invalidate(myAdsProvider)),
      _ => const LinearProgressIndicator(),
    };
  }
}
