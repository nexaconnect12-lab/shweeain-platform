import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/design/tokens.dart';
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

/// A heading with an optional hint above a question.
class Question extends StatelessWidget {
  const Question({super.key, required this.label, this.hint, required this.child});

  final String label;
  final String? hint;
  final Widget child;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return Padding(
      padding: const EdgeInsets.only(bottom: Space.xl),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        spacing: Space.s,
        children: [
          Text(label, style: theme.textTheme.titleSmall),
          if (hint != null)
            Text(hint!, style: theme.textTheme.bodySmall?.copyWith(color: theme.colorScheme.onSurfaceVariant)),
          child,
        ],
      ),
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
    if (value != old.value && value != _controller.text) {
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
    maxLength: widget.maxLength,
    maxLines: widget.maxLines,
    minLines: 1,
    inputFormatters: widget.inputFormatters,
    decoration: InputDecoration(
      label: widget.label == null ? null : FitText(widget.label!),
      hintText: widget.hint,
      prefixText: widget.prefixText,
      suffixIcon: widget.suffix,
      errorText: widget.errorText,
      border: const OutlineInputBorder(),
    ),
  );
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
