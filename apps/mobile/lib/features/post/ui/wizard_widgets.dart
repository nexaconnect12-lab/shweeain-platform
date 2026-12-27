import 'dart:async';

import 'package:flutter/foundation.dart' show mapEquals, setEquals;
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/design/tokens.dart';
import '../../../core/format/formatters.dart';
import '../../../core/widgets/fit_text.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../state/post_state.dart';

/// A photo's small version, or a placeholder while it loads or when there is none.
class PhotoThumbnail extends ConsumerWidget {
  const PhotoThumbnail({super.key, required this.id});

  final String? id;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final scheme = Theme.of(context).colorScheme;
    final placeholder = ColoredBox(
      color: scheme.surfaceContainerHighest,
      child: Icon(Icons.photo_outlined, color: scheme.onSurfaceVariant),
    );
    final id = this.id;
    if (id == null) {
      return ClipRRect(borderRadius: BorderRadius.circular(8), child: placeholder);
    }

    final bytes = ref.watch(photoThumbnailProvider(id));
    return ClipRRect(
      borderRadius: BorderRadius.circular(8),
      child: switch (bytes) {
        AsyncData(:final value) => Image.memory(value, fit: BoxFit.cover, gaplessPlayback: true),
        _ => placeholder,
      },
    );
  }
}

/// What the questions of a wizard page need to mark themselves.
class QuestionMarks extends InheritedWidget {
  const QuestionMarks({
    super.key,
    required this.required,
    this.checked = false,
    this.refused = const {},
    this.focus,
    required super.child,
  });

  /// The required questions and whether each is answered.
  final Map<String, bool> required;

  /// After the check on the last page, questions still open say so.
  final bool checked;

  /// Questions whose answer the check did not accept.
  final Set<String> refused;

  /// The question to scroll to.
  final String? focus;

  static QuestionMarks? of(BuildContext context) => context.dependOnInheritedWidgetOfExactType<QuestionMarks>();

  @override
  bool updateShouldNotify(QuestionMarks old) =>
      !mapEquals(required, old.required) ||
      checked != old.checked ||
      !setEquals(refused, old.refused) ||
      focus != old.focus;
}

/// "Required" next to a question: in colour until it is answered.
class RequiredBadge extends StatelessWidget {
  const RequiredBadge({super.key, required this.answered, this.text});

  final bool answered;
  final String? text;

  @override
  Widget build(BuildContext context) {
    final scheme = Theme.of(context).colorScheme;
    return DecoratedBox(
      decoration: BoxDecoration(
        color: answered ? scheme.surfaceContainerHighest : scheme.errorContainer,
        borderRadius: BorderRadius.circular(8),
      ),
      child: Padding(
        padding: const EdgeInsets.symmetric(horizontal: Space.s, vertical: 2),
        child: Text(
          text ?? AppLocalizations.of(context).requiredMark,
          style: Theme.of(context).textTheme.labelMedium
              ?.copyWith(color: answered ? scheme.onSurfaceVariant : scheme.onErrorContainer),
        ),
      ),
    );
  }
}

/// A heading with an optional hint above a question. With a [field] it marks itself as required when it is
/// ([QuestionMarks]), and shows itself when the check on the last page leads to it.
class Question extends StatefulWidget {
  const Question({
    super.key,
    required this.label,
    this.hint,
    this.field,
    this.requiredText,
    this.scrollTo = true,
    required this.child,
  });

  final String label;
  final String? hint;

  /// The answer's path in the draft.
  final String? field;

  /// Instead of "Required".
  final String? requiredText;

  /// False for the second of two questions with the same [field].
  final bool scrollTo;
  final Widget child;

  @override
  State<Question> createState() => _QuestionState();
}

class _QuestionState extends State<Question> {
  String? _shown;

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    final focus = QuestionMarks.of(context)?.focus;
    if (widget.scrollTo && focus != null && focus == widget.field && focus != _shown) {
      WidgetsBinding.instance.addPostFrameCallback((_) {
        if (mounted) {
          unawaited(Scrollable.ensureVisible(context, alignment: 0.1));
        }
      });
    }
    _shown = focus;
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final marks = QuestionMarks.of(context);
    final answered = marks?.required[widget.field];
    final refused = marks?.refused.contains(widget.field) ?? false;
    final open = (marks?.checked ?? false) && answered == false;
    final body = Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      spacing: Space.s,
      children: [
        Wrap(
          spacing: Space.s,
          runSpacing: Space.xs,
          crossAxisAlignment: WrapCrossAlignment.center,
          children: [
            Text(widget.label, style: theme.textTheme.titleSmall),
            if (answered != null) RequiredBadge(answered: answered, text: widget.requiredText),
          ],
        ),
        if (widget.hint != null)
          Text(widget.hint!, style: theme.textTheme.bodySmall?.copyWith(color: theme.colorScheme.onSurfaceVariant)),
        if (open || refused)
          Text(
            open ? l10n.requiredOpen : l10n.answerNotAccepted,
            style: theme.textTheme.bodyMedium?.copyWith(color: theme.colorScheme.error),
          ),
        widget.child,
      ],
    );
    return Padding(
      padding: const EdgeInsets.only(bottom: Space.xl),
      child: open || refused
          ? DecoratedBox(
              decoration: BoxDecoration(
                border: Border.all(color: theme.colorScheme.error, width: 2),
                borderRadius: BorderRadius.circular(12),
              ),
              child: Padding(
                padding: const EdgeInsets.all(Space.m),
                child: SizedBox(width: double.infinity, child: body),
              ),
            )
          : body,
    );
  }
}

/// One answer from a few options. Tapping the chosen one again clears it: "not stated" is always possible.
class SingleChoice extends StatelessWidget {
  const SingleChoice({
    super.key,
    required this.options,
    required this.value,
    required this.labelOf,
    required this.onChanged,
  });

  final List<String> options;
  final String? value;
  final String Function(String option) labelOf;
  final ValueChanged<String?> onChanged;

  @override
  Widget build(BuildContext context) => Wrap(
    spacing: Space.s,
    runSpacing: Space.s,
    children: [
      for (final option in options)
        ChoiceChip(
          label: Text(labelOf(option)),
          selected: value == option,
          onSelected: (on) => onChanged(on ? option : null),
        ),
    ],
  );
}

/// A text answer that keeps its own cursor while the draft saves in the background.
class AnswerField extends StatefulWidget {
  const AnswerField({
    super.key,
    required this.value,
    required this.onChanged,
    this.label,
    this.hint,
    this.keyboardType,
    this.maxLength,
    this.maxLines = 1,
    this.inputFormatters,
    this.prefixText,
    this.suffix,
    this.errorText,
  });

  final String? value;
  final ValueChanged<String> onChanged;
  final String? label;
  final String? hint;
  final TextInputType? keyboardType;
  final int? maxLength;
  final int maxLines;
  final List<TextInputFormatter>? inputFormatters;
  final String? prefixText;
  final Widget? suffix;
  final String? errorText;

  @override
  State<AnswerField> createState() => _AnswerFieldState();
}

class _AnswerFieldState extends State<AnswerField> {
  late final TextEditingController _controller = TextEditingController(text: widget.value ?? '');

  @override
  void didUpdateWidget(AnswerField old) {
    super.didUpdateWidget(old);
    // Only a change from outside (a template, a reload) replaces the text; the user's own typing never does.
    final value = widget.value ?? '';
    if (value != (old.value ?? '') && value != _controller.text) {
      _controller.text = value;
    }
  }

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => TextField(
    controller: _controller,
    onChanged: widget.onChanged,
    keyboardType: widget.keyboardType,
    // Counted like the server does (UTF-16), so a Myanmar text that fits here fits there too.
    maxLength: widget.maxLength,
    maxLengthEnforcement: MaxLengthEnforcement.none,
    buildCounter: widget.maxLength == null
        ? null
        : (context, {required currentLength, required isFocused, required maxLength}) =>
              Text('${_controller.text.length}/${widget.maxLength}'),
    maxLines: widget.maxLines,
    minLines: 1,
    inputFormatters: [...?widget.inputFormatters, if (widget.maxLength case final max?) _TextLimit(max)],
    decoration: InputDecoration(
      label: widget.label == null ? null : FitText(widget.label!),
      hintText: widget.hint,
      prefixText: widget.prefixText,
      suffixIcon: widget.suffix,
      errorText: widget.errorText,
      errorMaxLines: 3,
      border: const OutlineInputBorder(),
    ),
  );
}

/// Cuts a text at [max] UTF-16 units, never inside a character.
class _TextLimit extends TextInputFormatter {
  _TextLimit(this.max);

  final int max;

  @override
  TextEditingValue formatEditUpdate(TextEditingValue oldValue, TextEditingValue newValue) {
    if (newValue.text.length <= max) {
      return newValue;
    }

    // At the limit, more typing changes nothing; a long paste is cut.
    if (oldValue.text.length == max && oldValue.selection.isCollapsed) {
      return oldValue;
    }

    final kept = StringBuffer();
    for (final character in newValue.text.characters) {
      if (kept.length + character.length > max) {
        break;
      }

      kept.write(character);
    }

    return TextEditingValue(
      text: kept.toString(),
      selection: TextSelection.collapsed(offset: kept.length),
    );
  }
}

/// A number between [min] and [max]. Anything else is explained at the field and counts as not answered: the server
/// refuses the whole draft for one wrong number, and every later answer would stay unsaved.
class NumberField extends StatefulWidget {
  const NumberField({
    super.key,
    required this.value,
    required this.onChanged,
    required this.min,
    this.max,
    this.step,
    this.money = false,
    this.label,
  });

  final num? value;
  final ValueChanged<num?> onChanged;
  final num min;

  /// None for amounts of money.
  final num? max;

  /// The number is a multiple of this.
  final num? step;
  final bool money;
  final String? label;

  @override
  State<NumberField> createState() => _NumberFieldState();
}

class _NumberFieldState extends State<NumberField> {
  String? _typed;

  num? _read(String text) {
    final number = num.tryParse(text.trim());
    final step = widget.step;
    return number == null ||
            number < widget.min ||
            (widget.max != null && number > widget.max!) ||
            (step != null && number % step != 0)
        ? null
        : number;
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final value = widget.value;
    // What was typed stays as typed ("1.", or a number out of range) while the draft agrees with it.
    final typed = _typed != null && _read(_typed!) == value ? _typed! : null;
    final wrong = typed != null && typed.trim().isNotEmpty && value == null;
    final decimals = widget.money || widget.step != null;
    return AnswerField(
      label: widget.label,
      value: typed ?? (value == null ? '' : Formatters.decimal(value).replaceAll(',', '')),
      prefixText: widget.money ? 'S\$ ' : null,
      keyboardType: TextInputType.numberWithOptions(decimal: decimals),
      inputFormatters: decimals ? moneyInput : wholeNumber,
      errorText: !wrong
          ? null
          : widget.max == null
          ? l10n.numberAboveZero
          : widget.step != null
          ? l10n.numberHalfSteps(Formatters.decimal(widget.min), Formatters.decimal(widget.max!))
          : l10n.numberRange(Formatters.decimal(widget.min), Formatters.decimal(widget.max!)),
      onChanged: (text) {
        setState(() => _typed = text);
        widget.onChanged(_read(text));
      },
    );
  }
}

/// Whole numbers only (counts, months).
final wholeNumber = [FilteringTextInputFormatter.digitsOnly, LengthLimitingTextInputFormatter(4)];

/// Money: digits with up to two decimals.
final moneyInput = [FilteringTextInputFormatter.allow(RegExp(r'^\d{0,6}(\.\d{0,2})?'))];

/// The save state in the app bar (FR-LST-02).
class SaveIndicator extends StatelessWidget {
  const SaveIndicator({super.key, required this.status});

  final SaveStatus status;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final (icon, text) = switch (status) {
      SaveStatus.saved => (Icons.cloud_done_outlined, l10n.draftSaved),
      SaveStatus.pending || SaveStatus.saving => (Icons.cloud_upload_outlined, l10n.draftSaving),
      SaveStatus.failed => (Icons.cloud_off_outlined, l10n.draftSaveFailed),
      SaveStatus.conflict => (Icons.sync_problem_outlined, l10n.draftConflictShort),
    };
    return Semantics(
      liveRegion: true,
      child: Padding(
        padding: const EdgeInsetsDirectional.only(end: Space.l),
        child: Row(
          mainAxisSize: MainAxisSize.min,
          spacing: Space.xs,
          children: [
            Icon(icon, size: 18, color: theme.colorScheme.onSurfaceVariant),
            Text(text, style: theme.textTheme.labelSmall?.copyWith(color: theme.colorScheme.onSurfaceVariant)),
          ],
        ),
      ),
    );
  }
}
