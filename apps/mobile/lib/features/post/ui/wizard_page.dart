import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api/api_client.dart';
import '../../../core/api/api_error_view.dart';
import '../../../core/design/large_text.dart';
import '../../../core/design/tokens.dart';
import '../../../core/format/formatters.dart';
import '../../../core/routing/app_routes.dart';
import '../../../core/widgets/adaptive_dialog.dart';
import '../../../core/widgets/contact_channels_picker.dart';
import '../../../core/widgets/fit_text.dart';
import '../../../core/widgets/loading.dart';
import '../../../core/widgets/page_scaffold.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../advertiser/state/advertiser_state.dart';
import '../../amenities/amenity_widgets.dart';
import '../../my_ads/state/my_ads_state.dart';
import '../../my_ads/ui/my_ads_labels.dart';
import '../../search/ui/search_labels.dart';
import '../data/description_template.dart';
import '../data/post_models.dart';
import '../data/required_answers.dart';
import '../state/ai_help_state.dart';
import '../state/post_state.dart';
import 'ai_help_card.dart';
import 'post_labels.dart';
import 'wizard_widgets.dart';

/// The ad wizard (FR-LST-01): the 23 question groups of the agreement on nine screens, then a preview with the
/// server's check, the declarations reminder and publishing (FR-LST-06). Every answer is saved as a draft while the
/// user types (FR-LST-02); questions that do not apply stay hidden (progressive disclosure).
///
/// [WizardPage.edit] opens a published listing instead (Phase 14, FR-LST-08): the address, property and rooms are
/// fixed, nothing is saved until Save, and the server decides whether the change goes live or waits for review.
class WizardPage extends ConsumerStatefulWidget {
  const WizardPage({super.key, required this.draftId}) : editing = false;

  const WizardPage.edit({super.key, required String listingId}) : draftId = listingId, editing = true;

  /// The draft, or the listing when [editing].
  final String draftId;
  final bool editing;

  @override
  ConsumerState<WizardPage> createState() => _WizardPageState();
}

class _WizardPageState extends ConsumerState<WizardPage> {
  WizardStep? _step;
  bool _saving = false;

  /// The question the check on the last page led to; the button then leads straight back to the check.
  String? _focus;
  bool _fixing = false;
  bool _checked = false;
  Set<String> _refused = const {};

  /// The steps a published listing may change.
  static const _editSteps = [
    WizardStep.offer,
    WizardStep.moveIn,
    WizardStep.amenities,
    WizardStep.photos,
    WizardStep.text,
    WizardStep.contact,
  ];

  List<WizardStep> get _steps => widget.editing ? _editSteps : WizardStep.values;

  DraftEditor get _editor => widget.editing
      ? ref.read(listingEditorProvider(widget.draftId).notifier)
      : ref.read(draftEditorProvider(widget.draftId).notifier);

  void _retry() => widget.editing
      ? ref.invalidate(listingEditorProvider(widget.draftId))
      : ref.invalidate(draftEditorProvider(widget.draftId));

  /// Opens the question of [problem], one of [problems], to be answered.
  Future<void> _fix(DraftProblem problem, List<DraftProblem> problems) async {
    final question = PostLabels.questionOf(problem);
    _focus = question;
    _fixing = true;
    _refused = {
      for (final p in problems)
        if (p.code != 'listing.field_required') ?PostLabels.questionOf(p),
    };
    await _go(WizardStepLabels.forField(question));
  }

  Future<void> _go(WizardStep step) async {
    if (step == WizardStep.preview) {
      _checked = true;
      _fixing = false;
      _focus = null;
    }

    if (widget.editing) {
      setState(() => _step = step);
      return;
    }

    _editor.set('step', step.index);
    await _editor.flush();
    if (mounted) {
      setState(() => _step = step);
    }
  }

  /// Edit mode: sends every change at once and says whether it is live or waits for review.
  Future<void> _save() async {
    final l10n = AppLocalizations.of(context);
    final editor = ref.read(listingEditorProvider(widget.draftId).notifier);
    setState(() => _saving = true);
    await editor.photosArrived();
    final saved = await editor.flush();
    if (!mounted) {
      return;
    }

    setState(() => _saving = false);
    final status = ref.read(listingEditorProvider(widget.draftId)).value?.status;
    if (!saved) {
      if (status != SaveStatus.conflict) {
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(MyAdsLabels.error(l10n, editor.lastError))));
      }

      return;
    }

    final edit = editor.lastEdit;
    ref
      ..invalidate(myAdsProvider)
      ..invalidate(myAdProvider(widget.draftId))
      ..invalidate(myAdHistoryProvider(widget.draftId));
    if (edit != null && edit.heldForReview) {
      final reasons = [for (final r in edit.reviewReasons) ?PostLabels.reviewReason(l10n, r)];
      await showDialog<void>(
        context: context,
        builder: (dialogContext) => AlertDialog(
          title: Text(l10n.editHeldTitle),
          content: Text([l10n.editHeldMessage, ...reasons].join('\n')),
          actions: [TextButton(onPressed: () => Navigator.of(dialogContext).pop(), child: Text(l10n.dialogOk))],
        ),
      );
    } else {
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(l10n.editSaved)));
    }

    if (mounted) {
      context.pop();
    }
  }

  /// Edit mode: leaving with unsaved changes asks first.
  Future<void> _leave() async {
    final l10n = AppLocalizations.of(context);
    final unsaved =
        (widget.editing
                ? ref.read(listingEditorProvider(widget.draftId))
                : ref.read(draftEditorProvider(widget.draftId)))
            .value
            ?.status !=
        SaveStatus.saved;
    final leave =
        !unsaved ||
        await showConfirmDialog(
          context,
          title: l10n.editDiscardTitle,
          message: l10n.editDiscardMessage,
          cancelLabel: l10n.dialogCancel,
          confirmLabel: l10n.editDiscard,
          destructive: true,
        );
    if (leave && mounted) {
      context.pop();
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    // Keeps an AI answer while the advertiser looks at another step.
    ref.listen(aiHelpProvider(widget.draftId), (_, _) {});
    final editor = widget.editing
        ? ref.watch(listingEditorProvider(widget.draftId))
        : ref.watch(draftEditorProvider(widget.draftId));

    return switch (editor) {
      AsyncData(:final value) => _buildWizard(context, l10n, value),
      AsyncError(:final error) => PageScaffold(
        appBar: AppBar(title: FitText(l10n.postTitle)),
        body: ApiErrorView(error: error, onRetry: _retry),
      ),
      _ => PageScaffold(
        appBar: AppBar(title: FitText(widget.editing ? l10n.editTitle : l10n.postTitle)),
        body: const Loading(),
      ),
    };
  }

  Widget _buildWizard(BuildContext context, AppLocalizations l10n, DraftEditorState state) {
    final steps = _steps;
    final step =
        _step ??
        (widget.editing ? steps.first : WizardStep.values[state.data.step.clamp(0, WizardStep.preview.index - 1)]);
    final position = steps.indexOf(step);
    final last = step == WizardStep.preview;
    // What an edit cannot change. With large text it scrolls with the first step.
    final locked = widget.editing && position == 0
        ? MaterialBanner(
            leading: const Icon(Icons.lock_outline),
            content: Text('${l10n.editLockedTitle}. ${l10n.editLockedMessage}'),
            actions: const [SizedBox.shrink()],
          )
        : null;
    final required = RequiredAnswers.of(state.data);
    final asksRequired = required.keys.any((path) => WizardStepLabels.forField(path) == step);
    final finalEditStep = widget.editing && position == steps.length - 1;
    final body = switch (step) {
      WizardStep.location => _LocationStep(state: state, editor: _editor),
      WizardStep.property => _PropertyStep(data: state.data, editor: _editor),
      WizardStep.rooms => _RoomsStep(data: state.data, editor: _editor),
      WizardStep.offer => _OfferStep(data: state.data, editor: _editor, locked: widget.editing),
      WizardStep.moveIn => _MoveInStep(data: state.data, editor: _editor),
      WizardStep.amenities => _AmenitiesStep(data: state.data, editor: _editor),
      WizardStep.photos => _PhotosStep(data: state.data, uploads: state.uploads, editor: _editor),
      WizardStep.text => _TextStep(state: state, editor: _editor, steps: steps, onGo: _go),
      WizardStep.contact => _ContactStep(data: state.data, editor: _editor),
      WizardStep.preview => _PreviewStep(draftId: widget.draftId, onFix: _fix, onBack: () => _go(WizardStep.contact)),
    };

    return PopScope(
      canPop: !widget.editing && step == WizardStep.location,
      onPopInvokedWithResult: (popped, _) {
        if (popped) {
          // A saved edit is already on the server; an unsaved one was discarded on purpose.
          if (!widget.editing) {
            _editor.saveOnLeaving();
          }
        } else if (position > 0) {
          _go(steps[position - 1]);
        } else {
          _leave();
        }
      },
      child: PageScaffold(
        appBar: AppBar(
          title: FitText(step.title(l10n), wrap: true),
          actions: [if (!widget.editing) SaveIndicator(status: state.status)],
          bottom: PreferredSize(
            preferredSize: const Size.fromHeight(4),
            child: Semantics(
              label: l10n.wizardProgress(position + 1, steps.length),
              child: LinearProgressIndicator(value: (position + 1) / steps.length),
            ),
          ),
        ),
        body: Column(
          children: [
            if (state.status == SaveStatus.conflict)
              MaterialBanner(
                content: Text(widget.editing ? l10n.editConflict : l10n.draftConflict),
                actions: [TextButton(onPressed: _editor.reload, child: Text(l10n.draftReload))],
              ),
            if (locked != null && !isLargeText(context)) locked,
            Expanded(
              child: QuestionMarks(
                key: ValueKey(step),
                required: required,
                checked: _checked,
                refused: _refused,
                focus: _focus,
                child: last
                    ? body
                    : ListView(
                        padding: const EdgeInsets.all(Space.l),
                        children: [
                          if (locked != null && isLargeText(context)) locked,
                          if (asksRequired)
                            Padding(
                              padding: const EdgeInsets.only(bottom: Space.l),
                              child: Text(l10n.requiredIntro, style: Theme.of(context).textTheme.bodySmall),
                            ),
                          body,
                        ],
                      ),
              ),
            ),
          ],
        ),
        bottomNavigationBar: last
            ? null
            : SafeArea(
                child: Padding(
                  padding: const EdgeInsets.all(Space.l),
                  child: Row(
                    mainAxisAlignment: MainAxisAlignment.end,
                    children: [
                      // With large text there is no room for it; the title and the bar above show the step too.
                      if (!isLargeText(context))
                        Expanded(
                          child: Text(
                            l10n.wizardProgress(position + 1, steps.length),
                            style: Theme.of(context).textTheme.labelMedium,
                          ),
                        ),
                      if (position > 0)
                        TextButton(onPressed: () => _go(steps[position - 1]), child: Text(l10n.wizardBack)),
                      const SizedBox(width: Space.s),
                      if (finalEditStep)
                        FilledButton(
                          onPressed: _saving || state.status == SaveStatus.conflict ? null : _save,
                          child: Text(l10n.editSave),
                        )
                      else if (_fixing)
                        FilledButton(onPressed: () => _go(WizardStep.preview), child: Text(l10n.wizardBackToCheck))
                      else
                        FilledButton(onPressed: () => _go(steps[position + 1]), child: Text(l10n.wizardNext)),
                    ],
                  ),
                ),
              ),
      ),
    );
  }
}

// ---------------------------------------------------------------------------------------------------------------
// 1. Location: postal code with nearby MRT (FR-LST-03) and the private unit number (FR-LST-12).

class _LocationStep extends StatefulWidget {
  const _LocationStep({required this.state, required this.editor});

  final DraftEditorState state;
  final DraftEditor editor;

  @override
  State<_LocationStep> createState() => _LocationStepState();
}

class _LocationStepState extends State<_LocationStep> {
  late String _postal = widget.state.data.text('postalCode') ?? '';
  bool _looking = false;
  bool _notFound = false;

  Future<void> _lookUp() async {
    final l10n = AppLocalizations.of(context);
    setState(() {
      _looking = true;
      _notFound = false;
    });
    try {
      final address = await widget.editor.lookUp(_postal);
      if (mounted) {
        setState(() => _notFound = address == null);
      }
    } on ApiException catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(PostLabels.error(l10n, e))));
      }
    } finally {
      if (mounted) {
        setState(() => _looking = false);
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final address = widget.state.address;

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Question(
          label: l10n.postalCodeLabel,
          field: 'postalCode',
          hint: l10n.postalCodeHint,
          child: Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            spacing: Space.s,
            children: [
              Expanded(
                child: AnswerField(
                  value: _postal,
                  keyboardType: TextInputType.number,
                  inputFormatters: wholeNumber.take(1).toList(),
                  maxLength: 6,
                  onChanged: (v) => setState(() => _postal = v),
                ),
              ),
              FilledButton.tonal(
                onPressed: _looking || _postal.length != 6 ? null : _lookUp,
                child: Text(l10n.postalLookUp),
              ),
            ],
          ),
        ),
        if (_notFound)
          Padding(
            padding: const EdgeInsets.only(bottom: Space.l),
            child: Text(l10n.postalNotFound),
          ),
        if (address != null && address.postalCode == widget.state.data.text('postalCode'))
          Card(
            margin: const EdgeInsets.only(bottom: Space.xl),
            child: Padding(
              padding: const EdgeInsets.all(Space.l),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                spacing: Space.s,
                children: [
                  Text(address.line, style: theme.textTheme.titleSmall),
                  Text(l10n.postalAddressPrivate, style: theme.textTheme.bodySmall),
                  if (address.stations.isNotEmpty) ...[
                    Text(l10n.nearbyStationsTitle, style: theme.textTheme.labelLarge),
                    for (final s in address.stations.take(3))
                      Text(
                        '${s.codes.join(' ')}  ${l10n.localeName == 'my' ? s.nameMy ?? s.nameEn : s.nameEn}  '
                        '${SearchLabels.distance(l10n, s.distanceM)}',
                      ),
                  ],
                ],
              ),
            ),
          ),
        Question(
          label: l10n.unitNumberLabel,
          field: 'unitNumber',
          hint: l10n.unitNumberHint,
          child: UnitNumberField(value: widget.state.data.text('unitNumber'), editor: widget.editor),
        ),
      ],
    );
  }
}

/// The unit number is saved only once it has the form the server accepts (#05-123, 05-123A, B1-02): a half-typed one
/// would make every autosave fail. Until then the field shows how to write it.
class UnitNumberField extends StatefulWidget {
  const UnitNumberField({super.key, required this.value, required this.editor});

  final String? value;
  final DraftEditor editor;

  static final _pattern = RegExp(r'^#?[0-9A-Z]{1,3}-[0-9A-Z]{1,5}$');

  static bool isValid(String value) => _pattern.hasMatch(value.trim().toUpperCase());

  @override
  State<UnitNumberField> createState() => _UnitNumberFieldState();
}

class _UnitNumberFieldState extends State<UnitNumberField> {
  /// What was typed while it is not a unit number yet; the draft then has none.
  String? _invalid;

  void _changed(String value) {
    final text = value.trim();
    final valid = text.isEmpty || UnitNumberField.isValid(text);
    setState(() => _invalid = valid ? null : value);
    widget.editor.set('unitNumber', valid ? text : null);
  }

  @override
  Widget build(BuildContext context) => AnswerField(
    value: _invalid ?? widget.value,
    hint: '#05-123',
    maxLength: 12,
    errorText: _invalid != null ? AppLocalizations.of(context).unitNumberInvalid : null,
    onChanged: _changed,
  );
}

// ---------------------------------------------------------------------------------------------------------------
// 2. The home: type, flat type (HDB only), whether the owner lives there, other occupants.

class _PropertyStep extends StatelessWidget {
  const _PropertyStep({required this.data, required this.editor});

  final DraftData data;
  final DraftEditor editor;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final type = data.text('property.propertyType');
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Question(
          label: l10n.propertyTypeLabel,
          field: 'property.propertyType',
          child: SingleChoice(
            options: const ['hdb', 'condo', 'apartment', 'landed', 'shophouse', 'other'],
            value: type,
            labelOf: (v) => SearchLabels.propertyType(l10n, v) ?? v,
            onChanged: (v) => editor.edit((d) {
              var next = d.set('property.propertyType', v);
              if (v == 'landed') next = next.set('offer.floor', null);
              return v == 'hdb' ? next : next.set('property.flatType', null);
            }),
          ),
        ),
        if (type == 'hdb')
          Question(
            label: l10n.flatTypeLabel,
            child: SingleChoice(
              options: const ['one_room', 'two_room', 'three_room', 'four_room', 'five_room', 'executive', 'jumbo'],
              value: data.text('property.flatType'),
              labelOf: (v) => SearchLabels.flatType(l10n, v) ?? v,
              onChanged: (v) => editor.set('property.flatType', v),
            ),
          ),
        Question(
          label: l10n.ownerStayingLabel,
          field: 'property.ownerStaying',
          hint: type == 'hdb' ? l10n.ownerStayingHdbHint : null,
          child: SingleChoice(
            options: const ['yes', 'no'],
            value: data.text('property.ownerStaying'),
            labelOf: (v) => SearchLabels.yesNo(l10n, v) ?? v,
            onChanged: (v) => editor.set('property.ownerStaying', v),
          ),
        ),
        Question(
          label: l10n.otherOccupantsLabel,
          field: 'property.otherOccupants',
          hint: l10n.otherOccupantsHint,
          child: NumberField(
            value: data.number('property.otherOccupants'),
            min: 0,
            max: 50,
            onChanged: (v) => editor.set('property.otherOccupants', v),
          ),
        ),
        // A house stands on the ground; the question is for homes in a building.
        if (type != 'landed')
          Question(
            label: l10n.floorLabel,
            field: 'offer.floor',
            hint: l10n.floorHint,
            child: SingleChoice(
              options: const ['low', 'middle', 'high'],
              value: data.text('offer.floor'),
              labelOf: (v) => SearchLabels.floor(l10n, v) ?? v,
              onChanged: (v) => editor.set('offer.floor', v),
            ),
          ),
      ],
    );
  }
}

// ---------------------------------------------------------------------------------------------------------------
// 3. Rooms: each with its type, bathroom, bed, furnishing and how many people it fits.

class _RoomsStep extends StatelessWidget {
  const _RoomsStep({required this.data, required this.editor});

  final DraftData data;
  final DraftEditor editor;

  static const maxRooms = 20;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final rooms = data.rooms;
    void setRoom(int i, String key, Object? value) => editor.set('rooms.$i.$key', value);

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(l10n.roomsIntro, style: Theme.of(context).textTheme.bodyMedium),
        const SizedBox(height: Space.s),
        RequiredBadge(answered: rooms.isNotEmpty, text: l10n.requiredRoom),
        const SizedBox(height: Space.l),
        for (var i = 0; i < rooms.length; i++)
          Card(
            margin: const EdgeInsets.only(bottom: Space.l),
            child: Padding(
              padding: const EdgeInsets.all(Space.l),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Row(
                    children: [
                      Expanded(child: Text(l10n.roomNumber(i + 1), style: Theme.of(context).textTheme.titleMedium)),
                      IconButton(
                        tooltip: l10n.roomRemove,
                        icon: const Icon(Icons.delete_outline),
                        onPressed: () => editor.edit((d) {
                          final list = d.list('rooms')..removeAt(i);
                          // Room positions shift: the offer's room choice is asked again.
                          return RequiredAnswers.withOnlyRoom(d.set('rooms', list).set('offer.roomIndexes', null));
                        }),
                      ),
                    ],
                  ),
                  Question(
                    label: l10n.roomTypeLabel,
                    field: 'rooms.$i.roomType',
                    child: SingleChoice(
                      options: const ['master', 'common', 'junior', 'study', 'studio', 'utility', 'other'],
                      value: rooms[i]['roomType'] as String?,
                      labelOf: (v) => SearchLabels.roomType(l10n, v) ?? v,
                      onChanged: (v) => setRoom(i, 'roomType', v),
                    ),
                  ),
                  Question(
                    label: l10n.bathroomLabel,
                    child: SingleChoice(
                      options: const ['attached', 'shared'],
                      value: rooms[i]['bathroomType'] as String?,
                      labelOf: (v) => SearchLabels.bathroom(l10n, v) ?? v,
                      onChanged: (v) => setRoom(i, 'bathroomType', v),
                    ),
                  ),
                  Question(
                    label: l10n.bedLabel,
                    child: SingleChoice(
                      options: const ['single', 'super_single', 'queen', 'king', 'bunk', 'none'],
                      value: rooms[i]['bedType'] as String?,
                      labelOf: (v) => SearchLabels.bed(l10n, v) ?? v,
                      onChanged: (v) => setRoom(i, 'bedType', v),
                    ),
                  ),
                  Question(
                    label: l10n.furnishingLabel,
                    child: SingleChoice(
                      options: const ['full', 'partial', 'none'],
                      value: rooms[i]['furnishing'] as String?,
                      labelOf: (v) => SearchLabels.furnishing(l10n, v) ?? v,
                      onChanged: (v) => setRoom(i, 'furnishing', v),
                    ),
                  ),
                  Question(
                    label: l10n.roomMaxOccupancyLabel,
                    field: 'rooms.$i.maxOccupancy',
                    child: NumberField(
                      value: rooms[i]['maxOccupancy'] as num?,
                      min: 1,
                      max: 50,
                      onChanged: (v) => setRoom(i, 'maxOccupancy', v),
                    ),
                  ),
                ],
              ),
            ),
          ),
        if (rooms.length < maxRooms)
          OutlinedButton.icon(
            onPressed: () => editor.edit(
              (d) => RequiredAnswers.withOnlyRoom(
                d.set('rooms', [
                  ...d.list('rooms'),
                  <String, Object?>{'roomType': 'common'},
                ]),
              ),
            ),
            icon: const Icon(Icons.add),
            label: Text(l10n.roomAdd),
          ),
      ],
    );
  }
}

// ---------------------------------------------------------------------------------------------------------------
// 4. The offer: what is rented, which rooms, rent with its basis, deposit, agent fee and utilities.

class _OfferStep extends StatelessWidget {
  const _OfferStep({required this.data, required this.editor, this.locked = false});

  final DraftData data;
  final DraftEditor editor;

  /// A published listing: the arrangement and rooms are shown but cannot change (the offer's identity).
  final bool locked;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final arrangement = data.text('offer.arrangement');
    final rooms = data.rooms;
    final chosen = {
      for (final i in data.list('offer.roomIndexes'))
        if (i is num) i.toInt(),
    };
    final deposit = data.text('offer.deposit.status');
    final fee = data.text('offer.agentFee.status');
    final utilities = data.text('offer.utilities.status');

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        if (locked)
          Question(
            label: l10n.arrangementLabel,
            child: Text(
              [
                SearchLabels.arrangement(l10n, arrangement ?? '') ?? '',
                if (arrangement != 'entire_property')
                  for (final i in chosen)
                    if (i < rooms.length)
                      '${l10n.roomNumber(i + 1)}: ${SearchLabels.roomType(l10n, rooms[i]['roomType'] as String? ?? '') ?? ''}',
              ].join(' · '),
            ),
          )
        else
          Question(
            label: l10n.arrangementLabel,
            field: 'offer.arrangement',
            child: SingleChoice(
              options: const ['whole_room', 'shared_room', 'bed_space', 'entire_property'],
              value: arrangement,
              labelOf: (v) => SearchLabels.arrangement(l10n, v) ?? v,
              onChanged: (v) => editor.edit((d) {
                final next = d.set('offer.arrangement', v);
                // The whole home covers every room.
                if (v == 'entire_property') {
                  return next.set('offer.roomIndexes', null).set('offer.priceBasis', 'per_property');
                }

                final basis = d.text('offer.priceBasis');
                return RequiredAnswers.withOnlyRoom(
                  basis == null || RequiredAnswers.basisFits(basis, v) ? next : next.set('offer.priceBasis', null),
                );
              }),
            ),
          ),
        if (!locked &&
            arrangement != null &&
            arrangement != 'entire_property' &&
            (rooms.length > 1 || (rooms.isNotEmpty && chosen.isEmpty)))
          Question(
            label: l10n.offerRoomsLabel,
            field: 'offer.roomIndexes',
            // Such an offer covers one room; another room is another ad.
            child: Wrap(
              spacing: Space.s,
              runSpacing: Space.s,
              children: [
                for (var i = 0; i < rooms.length; i++)
                  ChoiceChip(
                    label: Text(
                      '${l10n.roomNumber(i + 1)}: ${SearchLabels.roomType(l10n, rooms[i]['roomType'] as String? ?? '') ?? ''}',
                    ),
                    selected: chosen.length == 1 && chosen.contains(i),
                    onSelected: (on) => editor.set('offer.roomIndexes', on ? [i] : null),
                  ),
              ],
            ),
          ),
        Question(
          label: l10n.rentLabel,
          field: 'offer.priceAmount',
          child: NumberField(
            value: data.number('offer.priceAmount'),
            min: 0.01,
            money: true,
            onChanged: (v) => editor.set('offer.priceAmount', v),
          ),
        ),
        Question(
          label: l10n.priceBasisLabel,
          field: 'offer.priceBasis',
          hint: l10n.priceBasisHint,
          child: SingleChoice(
            options: [
              for (final basis in const ['per_person', 'per_bed', 'per_room', 'per_property'])
                if (RequiredAnswers.basisFits(basis, arrangement) || basis == data.text('offer.priceBasis')) basis,
            ],
            value: data.text('offer.priceBasis'),
            labelOf: (v) => switch (v) {
              'per_person' => l10n.basisPerPerson,
              'per_bed' => l10n.basisPerBed,
              'per_room' => l10n.basisPerRoom,
              _ => l10n.basisPerProperty,
            },
            onChanged: (v) => editor.set('offer.priceBasis', v),
          ),
        ),
        Question(
          label: l10n.depositLabel,
          child: SingleChoice(
            options: const ['required', 'none'],
            value: deposit,
            labelOf: (v) => v == 'none' ? l10n.valueNone : l10n.valueRequired,
            onChanged: (v) => editor.set('offer.deposit', v == null ? null : {'status': v}),
          ),
        ),
        if (deposit == 'required')
          Question(
            label: l10n.depositMonthsLabel,
            field: 'offer.deposit.months',
            hint: l10n.depositMonthsHint,
            child: NumberField(
              value: data.number('offer.deposit.months'),
              min: 0.5,
              max: 24,
              step: 0.5,
              onChanged: (v) => editor.set('offer.deposit.months', v),
            ),
          ),
        Question(
          label: l10n.agentFeeLabel,
          child: SingleChoice(
            options: const ['required', 'none'],
            value: fee,
            labelOf: (v) => v == 'none' ? l10n.valueNone : l10n.valueRequired,
            onChanged: (v) => editor.set('offer.agentFee', v == null ? null : {'status': v}),
          ),
        ),
        if (fee == 'required')
          Question(
            label: l10n.agentFeeAmountLabel,
            field: 'offer.agentFee.amount',
            child: NumberField(
              value: data.number('offer.agentFee.amount'),
              min: 0.01,
              money: true,
              onChanged: (v) => editor.set('offer.agentFee.amount', v),
            ),
          ),
        Question(
          label: l10n.utilitiesLabel,
          child: SingleChoice(
            options: const ['included', 'separate'],
            value: utilities,
            labelOf: (v) => v == 'included' ? l10n.utilitiesIncluded : l10n.utilitiesSeparate,
            onChanged: (v) => editor.set('offer.utilities', v == null ? null : {'status': v}),
          ),
        ),
        if (utilities == 'separate')
          Question(
            label: l10n.utilitiesAmountLabel,
            field: 'offer.utilities.amount',
            child: NumberField(
              value: data.number('offer.utilities.amount'),
              min: 0.01,
              money: true,
              onChanged: (v) => editor.set('offer.utilities.amount', v),
            ),
          ),
      ],
    );
  }
}

// ---------------------------------------------------------------------------------------------------------------
// 5. Move-in and house rules: date, lease, occupancy, for whom, cooking, smoking, visitors, pets.

class _MoveInStep extends StatelessWidget {
  const _MoveInStep({required this.data, required this.editor});

  final DraftData data;
  final DraftEditor editor;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final from = DateTime.tryParse(data.text('offer.availableFrom') ?? '');
    Widget policy(String label, String path) => Question(
      label: label,
      child: SingleChoice(
        options: const ['allowed', 'restricted', 'not_allowed'],
        value: data.text(path),
        labelOf: (v) => SearchLabels.policy(l10n, v) ?? v,
        onChanged: (v) => editor.set(path, v),
      ),
    );

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Question(
          label: l10n.availableFromLabel,
          field: 'offer.availableFrom',
          child: OutlinedButton.icon(
            icon: const Icon(Icons.event_outlined),
            label: Text(from == null ? l10n.availableFromPick : Formatters.date(from, l10n.localeName)),
            onPressed: () async {
              final today = DateUtils.dateOnly(DateTime.now());
              final picked = await showDatePicker(
                context: context,
                initialDate: from != null && !from.isBefore(today) ? from : today,
                firstDate: today,
                lastDate: today.add(const Duration(days: 366)),
              );
              if (picked != null) {
                final iso =
                    '${picked.year.toString().padLeft(4, '0')}-${picked.month.toString().padLeft(2, '0')}-'
                    '${picked.day.toString().padLeft(2, '0')}';
                editor.set('offer.availableFrom', iso);
              }
            },
          ),
        ),
        Question(
          label: l10n.leaseLabel,
          field: 'offer.minLeaseMonths',
          hint: data.text('property.propertyType') == 'hdb' ? l10n.leaseHdbHint : l10n.leaseHint,
          child: Row(
            spacing: Space.s,
            children: [
              Expanded(
                child: NumberField(
                  label: l10n.leaseMinLabel,
                  value: data.number('offer.minLeaseMonths'),
                  min: 1,
                  max: 120,
                  onChanged: (v) => editor.set('offer.minLeaseMonths', v),
                ),
              ),
              Expanded(
                child: NumberField(
                  label: l10n.leaseMaxLabel,
                  value: data.number('offer.maxLeaseMonths'),
                  min: 1,
                  max: 120,
                  onChanged: (v) => editor.set('offer.maxLeaseMonths', v),
                ),
              ),
            ],
          ),
        ),
        Question(
          label: l10n.occupancyLabel,
          field: 'offer.maxOccupancy',
          hint: l10n.occupancyHint,
          child: Row(
            spacing: Space.s,
            children: [
              Expanded(
                child: NumberField(
                  label: l10n.occupancyMaxLabel,
                  value: data.number('offer.maxOccupancy'),
                  min: 1,
                  max: 50,
                  onChanged: (v) => editor.set('offer.maxOccupancy', v),
                ),
              ),
              Expanded(
                child: NumberField(
                  label: l10n.occupancyCurrentLabel,
                  value: data.number('offer.currentOccupants'),
                  min: 0,
                  max: 50,
                  onChanged: (v) => editor.set('offer.currentOccupants', v),
                ),
              ),
            ],
          ),
        ),
        Question(
          label: l10n.forGenderLabel,
          field: 'offer.forGender',
          child: SingleChoice(
            options: const ['male', 'female', 'both'],
            value: data.text('offer.forGender'),
            labelOf: (v) => SearchLabels.gender(l10n, v) ?? v,
            onChanged: (v) => editor.set('offer.forGender', v),
          ),
        ),
        Question(
          label: l10n.couplesLabel,
          field: 'offer.couples',
          child: SingleChoice(
            options: const ['yes', 'no'],
            value: data.text('offer.couples'),
            labelOf: (v) => SearchLabels.couples(l10n, v) ?? v,
            onChanged: (v) => editor.set('offer.couples', v),
          ),
        ),
        Question(
          label: l10n.airconLabel,
          field: 'offer.aircon',
          hint: l10n.airconHint,
          child: SingleChoice(
            options: const ['any_time', 'limited_hours'],
            value: data.text('offer.aircon'),
            labelOf: (v) => SearchLabels.aircon(l10n, v) ?? v,
            onChanged: (v) => editor.set('offer.aircon', v),
          ),
        ),
        Question(
          label: l10n.cookingLabel,
          child: SingleChoice(
            options: const ['full', 'light', 'none'],
            value: data.text('offer.cooking'),
            labelOf: (v) => SearchLabels.cooking(l10n, v) ?? v,
            onChanged: (v) => editor.set('offer.cooking', v),
          ),
        ),
        policy(l10n.smokingLabel, 'offer.smoking'),
        policy(l10n.visitorsLabel, 'offer.visitors'),
        policy(l10n.petsLabel, 'offer.pets'),
      ],
    );
  }
}

// ---------------------------------------------------------------------------------------------------------------
// 6. Amenities: optional; what is not ticked is "not stated" (owner decision 2026-12-25).

class _AmenitiesStep extends StatelessWidget {
  const _AmenitiesStep({required this.data, required this.editor});

  final DraftData data;
  final DraftEditor editor;

  /// `OfferTerms.MaxAmenities` on the server.
  static const _max = 50;

  @override
  Widget build(BuildContext context) => Column(
    crossAxisAlignment: CrossAxisAlignment.start,
    children: [
      Text(AppLocalizations.of(context).amenitiesIntro, style: Theme.of(context).textTheme.bodyMedium),
      const SizedBox(height: Space.s),
      AmenityPicker(
        selected: {
          for (final id in data.list('offer.amenityIds'))
            if (id is num) id.toInt(),
        },
        max: _max,
        onChanged: (ids) => editor.set('offer.amenityIds', ids.toList()..sort()),
      ),
    ],
  );
}

// ---------------------------------------------------------------------------------------------------------------
// 7. Photos (FR-LST-04): pick, upload, reorder; the first is the cover.

class _PhotosStep extends ConsumerStatefulWidget {
  const _PhotosStep({required this.data, required this.uploads, required this.editor});

  final DraftData data;
  final PhotoUploads uploads;
  final DraftEditor editor;

  @override
  ConsumerState<_PhotosStep> createState() => _PhotosStepState();
}

class _PhotosStepState extends ConsumerState<_PhotosStep> {
  Future<void> _add() async {
    final max = ref.read(maxPhotosProvider).value ?? defaultMaxPhotos;
    final room = max - widget.data.photoIds.length;
    final picked = await ref.read(photoPickerProvider).pick(max: room);
    if (picked.isNotEmpty && mounted) {
      await _sayRefused(widget.editor.addPhotos(picked, limit: max));
    }
  }

  Future<void> _retry() =>
      _sayRefused(widget.editor.retryPhotos(limit: ref.read(maxPhotosProvider).value ?? defaultMaxPhotos));

  Future<void> _sayRefused(Future<int> uploading) async {
    final refused = await uploading;
    if (mounted && refused > 0) {
      ScaffoldMessenger.of(context)
          .showSnackBar(SnackBar(content: Text(AppLocalizations.of(context).photosFailed(refused))));
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final ids = widget.data.photoIds;
    final uploads = widget.uploads;
    final max = ref.watch(maxPhotosProvider).value ?? defaultMaxPhotos;
    final theme = Theme.of(context);

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      spacing: Space.l,
      children: [
        Text(l10n.photosIntro, style: theme.textTheme.bodyMedium),
        Text(l10n.photosPrivacy, style: theme.textTheme.bodySmall?.copyWith(color: theme.colorScheme.onSurfaceVariant)),
        Wrap(
          spacing: Space.l,
          runSpacing: Space.s,
          crossAxisAlignment: WrapCrossAlignment.center,
          children: [
            FilledButton.tonalIcon(
              onPressed: uploads.running || ids.length >= max ? null : _add,
              icon: const Icon(Icons.add_photo_alternate_outlined),
              label: Text(l10n.photosAdd),
            ),
            Text(l10n.photosCount(ids.length, max)),
          ],
        ),
        if (uploads.running) ...[
          LinearProgressIndicator(
            value: uploads.done == 0 ? null : uploads.done / uploads.total,
            semanticsLabel: l10n.photosUploading(uploads.done, uploads.total),
          ),
          ExcludeSemantics(child: Text(l10n.photosUploading(uploads.done, uploads.total))),
        ] else if (uploads.failed.isNotEmpty)
          Card(
            margin: EdgeInsets.zero,
            child: Padding(
              padding: const EdgeInsets.all(Space.m),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                spacing: Space.s,
                children: [
                  Semantics(liveRegion: true, child: Text(l10n.photosNotUploaded(uploads.failed.length))),
                  Wrap(
                    spacing: Space.s,
                    runSpacing: Space.xs,
                    children: [
                      FilledButton.tonal(onPressed: _retry, child: Text(l10n.tryAgain)),
                      TextButton(onPressed: widget.editor.leaveOutFailedPhotos, child: Text(l10n.photosLeaveOut)),
                    ],
                  ),
                ],
              ),
            ),
          ),
        if (ids.isNotEmpty)
          ReorderableListView(
            shrinkWrap: true,
            physics: const NeverScrollableScrollPhysics(),
            buildDefaultDragHandles: false,
            onReorderItem: widget.editor.movePhoto,
            children: [
              for (var i = 0; i < ids.length; i++)
                ListTile(
                  key: ValueKey(ids[i]),
                  contentPadding: EdgeInsets.zero,
                  // Room around the 56 high thumbnail: the default row is lower, and the photos would touch.
                  minTileHeight: 72,
                  leading: SizedBox(width: 72, height: 56, child: PhotoThumbnail(id: ids[i])),
                  title: Text(i == 0 ? l10n.photoCover : l10n.photoNumber(i + 1)),
                  trailing: Row(
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      if (i > 0)
                        IconButton(
                          tooltip: l10n.photoMakeCover,
                          icon: const Icon(Icons.star_outline),
                          onPressed: () => widget.editor.movePhoto(i, 0),
                        ),
                      IconButton(
                        tooltip: l10n.photoRemove,
                        icon: const Icon(Icons.delete_outline),
                        onPressed: () => widget.editor.removePhoto(ids[i]),
                      ),
                      ReorderableDragStartListener(index: i, child: const Icon(Icons.drag_handle)),
                    ],
                  ),
                ),
            ],
          ),
      ],
    );
  }
}

// ---------------------------------------------------------------------------------------------------------------
// 8. Title and description in Myanmar and English, written from a template on request (FR-LST-05).

class _TextStep extends StatelessWidget {
  const _TextStep({required this.state, required this.editor, required this.steps, required this.onGo});

  final DraftEditorState state;
  final DraftEditor editor;
  final List<WizardStep> steps;
  final void Function(WizardStep step) onGo;

  Future<void> _write(BuildContext context) async {
    final l10n = AppLocalizations.of(context);
    final data = state.data;
    final hasText = [
      'text.titleMy',
      'text.titleEn',
      'text.descriptionMy',
      'text.descriptionEn',
    ].any((p) => data.text(p) != null);
    if (hasText &&
        !await showConfirmDialog(
          context,
          title: l10n.templateReplaceTitle,
          message: l10n.templateReplaceMessage,
          cancelLabel: l10n.dialogCancel,
          confirmLabel: l10n.templateReplaceButton,
        )) {
      return;
    }

    final station = state.address?.stations.firstOrNull;
    final my = DescriptionTemplate.write(
      lookupAppLocalizations(const Locale('my')),
      data,
      nearestStation: station?.nameMy ?? station?.nameEn,
    );
    final en = DescriptionTemplate.write(
      lookupAppLocalizations(const Locale('en')),
      data,
      nearestStation: station?.nameEn,
    );
    final hasTitle = my.title.isNotEmpty && en.title.isNotEmpty;
    editor.edit((d) {
      final next = d.set('text.descriptionMy', my.description).set('text.descriptionEn', en.description);
      return hasTitle ? next.set('text.titleMy', my.title).set('text.titleEn', en.title) : next;
    });
    if (!hasTitle && context.mounted) {
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(l10n.aiErrorNotEnoughAnswers)));
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final data = state.data;
    final theme = Theme.of(context);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(l10n.textIntro, style: theme.textTheme.bodyMedium),
        const SizedBox(height: Space.s),
        Text(
          l10n.textNoContactHint,
          style: theme.textTheme.bodySmall?.copyWith(color: theme.colorScheme.onSurfaceVariant),
        ),
        const SizedBox(height: Space.l),
        FilledButton.tonalIcon(
          onPressed: () => _write(context),
          icon: const Icon(Icons.auto_awesome_outlined),
          label: Text(l10n.templateWrite),
        ),
        const SizedBox(height: Space.xl),
        AiHelpCard(adId: state.id, data: data, editor: editor),
        MissingAnswersCard(data: data, steps: steps, onGo: onGo),
        Question(
          label: l10n.titleMyLabel,
          field: 'text',
          requiredText: l10n.requiredTitle,
          child: AnswerField(
            value: data.text('text.titleMy'),
            maxLength: 120,
            onChanged: (v) => editor.set('text.titleMy', v),
          ),
        ),
        Question(
          label: l10n.descriptionMyLabel,
          child: AnswerField(
            value: data.text('text.descriptionMy'),
            maxLength: 4000,
            maxLines: 8,
            keyboardType: TextInputType.multiline,
            onChanged: (v) => editor.set('text.descriptionMy', v),
          ),
        ),
        Question(
          label: l10n.titleEnLabel,
          field: 'text',
          requiredText: l10n.requiredTitle,
          scrollTo: false,
          child: AnswerField(
            value: data.text('text.titleEn'),
            maxLength: 120,
            onChanged: (v) => editor.set('text.titleEn', v),
          ),
        ),
        Question(
          label: l10n.descriptionEnLabel,
          child: AnswerField(
            value: data.text('text.descriptionEn'),
            maxLength: 4000,
            maxLines: 8,
            keyboardType: TextInputType.multiline,
            onChanged: (v) => editor.set('text.descriptionEn', v),
          ),
        ),
      ],
    );
  }
}

// ---------------------------------------------------------------------------------------------------------------
// 9. How tenants contact the advertiser. The numbers themselves come from the advertiser profile.

class _ContactStep extends StatelessWidget {
  const _ContactStep({required this.data, required this.editor});

  final DraftData data;
  final DraftEditor editor;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return Question(
      label: l10n.contactChannelsLabel,
      field: 'contactChannels',
      hint: l10n.contactChannelsHint,
      child: ContactChannelsPicker(
        selected: data.list('contactChannels'),
        onChanged: (channels) => editor.set('contactChannels', channels),
      ),
    );
  }
}

// ---------------------------------------------------------------------------------------------------------------
// 10. Preview: the server's check, the review notice, the declarations reminder and publishing (FR-LST-06).

class _PreviewStep extends ConsumerStatefulWidget {
  const _PreviewStep({required this.draftId, required this.onFix, required this.onBack});

  final String draftId;
  final void Function(DraftProblem problem, List<DraftProblem> problems) onFix;
  final VoidCallback onBack;

  @override
  ConsumerState<_PreviewStep> createState() => _PreviewStepState();
}

class _PreviewStepState extends ConsumerState<_PreviewStep> {
  late Future<DraftCheck> _check = ref.read(draftEditorProvider(widget.draftId).notifier).check();
  bool _publishing = false;

  Future<void> _publish() async {
    final l10n = AppLocalizations.of(context);
    setState(() => _publishing = true);
    try {
      final result = await ref.read(draftEditorProvider(widget.draftId).notifier).publish();
      if (mounted) {
        context.go(AppRoutes.published, extra: result);
      }
    } on ApiException catch (e) {
      if (e.code == 'listing.draft_not_found' && mounted) {
        // K-106: an earlier try may have published the draft (the answer was lost); My ads shows whether it did.
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(l10n.publishMaybeDone)));
        context.go(AppRoutes.myAds);
        return;
      }

      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(PostLabels.error(l10n, e))));
        setState(() {
          _publishing = false;
          _check = ref.read(draftEditorProvider(widget.draftId).notifier).check();
        });
      }
    }
  }

  /// The missing answer or what is wrong, the page it is on, and the way there.
  Widget _problem(BuildContext context, DraftProblem problem, List<DraftProblem> problems) {
    final l10n = AppLocalizations.of(context);
    final path = PostLabels.questionOf(problem);
    final step = WizardStepLabels.forField(path);
    final somewhere = step != WizardStep.preview;
    final question = problem.code == 'listing.field_required' ? null : PostLabels.question(l10n, path);
    return ListTile(
      contentPadding: EdgeInsets.zero,
      leading: Icon(Icons.error_outline, color: Theme.of(context).colorScheme.error),
      title: Text(PostLabels.problem(l10n, problem)),
      subtitle: somewhere ? Text([step.title(l10n), ?question].join(' · ')) : null,
      trailing: somewhere ? const Icon(Icons.chevron_right) : null,
      onTap: somewhere ? () => widget.onFix(problem, problems) : null,
    );
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final data = ref.watch(draftEditorProvider(widget.draftId)).value?.data ?? DraftData();
    final advertiser = ref.watch(advertiserControllerProvider).value;

    return FutureBuilder<DraftCheck>(
      future: _check,
      builder: (context, snapshot) {
        if (snapshot.hasError) {
          return ApiErrorView(
            error: snapshot.error!,
            onRetry: () => setState(() => _check = ref.read(draftEditorProvider(widget.draftId).notifier).check()),
          );
        }

        final check = snapshot.data;
        if (check == null) {
          return const Loading();
        }

        final title = l10n.localeName == 'my'
            ? data.text('text.titleMy') ?? data.text('text.titleEn')
            : data.text('text.titleEn') ?? data.text('text.titleMy');
        final price = data.number('offer.priceAmount');
        final problems = PostLabels.shown(check.problems, data);
        final reasons = [for (final r in check.reviewReasons) ?PostLabels.reviewReason(l10n, r)];

        return ListView(
          padding: const EdgeInsets.all(Space.l),
          children: [
            Card(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  if (data.photoIds.isNotEmpty)
                    AspectRatio(
                      aspectRatio: 4 / 3,
                      child: PhotoThumbnail(id: data.photoIds.first),
                    ),
                  Padding(
                    padding: const EdgeInsets.all(Space.l),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      spacing: Space.xs,
                      children: [
                        Text(title ?? l10n.draftUntitled, style: theme.textTheme.titleMedium),
                        if (price != null)
                          Text(l10n.pricePerMonth(Formatters.money(price)), style: theme.textTheme.titleSmall),
                        Text(
                          l10n.photosCount(
                            data.photoIds.length,
                            ref.watch(maxPhotosProvider).value ?? defaultMaxPhotos,
                          ),
                          style: theme.textTheme.bodySmall,
                        ),
                      ],
                    ),
                  ),
                ],
              ),
            ),
            const SizedBox(height: Space.l),
            if (check.problems.isNotEmpty) ...[
              Text(l10n.previewProblemsTitle, style: theme.textTheme.titleSmall),
              Text(l10n.previewProblemsHint, style: theme.textTheme.bodySmall),
              for (final problem in problems) _problem(context, problem, problems),
            ] else if (check.willBeReviewed)
              ListTile(
                contentPadding: EdgeInsets.zero,
                leading: const Icon(Icons.hourglass_top_outlined),
                title: Text(l10n.previewWillBeReviewed),
                subtitle: reasons.isEmpty ? null : Text(reasons.join('\n')),
              )
            else
              ListTile(
                contentPadding: EdgeInsets.zero,
                leading: Icon(Icons.check_circle_outline, color: theme.colorScheme.primary),
                title: Text(l10n.previewReady),
              ),
            const Divider(height: Space.xxl),
            ListTile(
              contentPadding: EdgeInsets.zero,
              leading: const Icon(Icons.assignment_turned_in_outlined),
              title: Text(l10n.previewDeclarationsTitle),
              subtitle: Text(
                advertiser?.readyToPublish ?? false ? l10n.previewDeclarationsAccepted : l10n.problemAdvertiserNotReady,
              ),
            ),
            const SizedBox(height: Space.xl),
            Row(
              children: [
                TextButton(onPressed: () => widget.onBack(), child: Text(l10n.wizardBack)),
                const Spacer(),
                FilledButton(
                  onPressed: check.canPublish && !_publishing ? _publish : null,
                  child: Text(check.willBeReviewed ? l10n.publishForReview : l10n.publishButton),
                ),
              ],
            ),
          ],
        );
      },
    );
  }
}
