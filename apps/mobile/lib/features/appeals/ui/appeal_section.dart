import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api/api_client.dart';
import '../../../core/design/tokens.dart';
import '../../../core/format/formatters.dart';
import '../../../core/widgets/fit_text.dart';
import '../../../core/widgets/reload_when_shown.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../notifications/ui/inbox_page.dart' show moderationReason;
import '../../reports/ui/report_sheet.dart' show Utf16LengthLimit;
import '../data/appeal_repository.dart';

/// A refused appeal in words. Unknown codes read as a general failure.
String appealError(AppLocalizations l10n, Object error) => switch (error) {
  ApiException(code: 'appeal.already_made') => l10n.appealErrorAlreadyMade,
  ApiException(code: 'appeal.window_closed') => l10n.appealTooLate,
  ApiException(code: 'appeal.explanation_invalid_characters') => l10n.reportErrorCharacters,
  ApiException(code: 'appeal.explanation_too_long') => l10n.reportErrorTooLong,
  ApiException(failure: ApiFailure.rateLimited) => l10n.reportErrorTooFast,
  ApiException(failure: ApiFailure.offline || ApiFailure.timeout) => l10n.errorOfflineMessage,
  _ => l10n.actionFailed,
};

/// On the user's own removed ad: why it was removed, and a way to ask once that somebody else looks again (ADR-0025).
class AppealSection extends ConsumerWidget {
  const AppealSection({super.key, required this.subject, required this.id});

  final AppealSubject subject;
  final String id;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final provider = appealProvider((subject, id));
    return switch (ref.watch(provider).keepingData) {
      AsyncData(value: null) => const SizedBox.shrink(),
      AsyncData(:final value?) => _content(context, l10n, value),
      AsyncError() => TextButton(onPressed: () => ref.invalidate(provider), child: Text(l10n.tryAgain)),
      _ => const LinearProgressIndicator(),
    };
  }

  Widget _content(BuildContext context, AppLocalizations l10n, AppealState state) {
    String date(DateTime at) => Formatters.date(at.toLocal(), l10n.localeName);
    final (removedAt, until, asked) = (state.removedAt, state.appealUntil, state.appealedAt);
    // Without a record of the decision there is nothing to say and nothing to ask.
    if (removedAt == null) {
      return const SizedBox.shrink();
    }

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      spacing: Space.s,
      children: [
        Text(l10n.appealRemoved(date(removedAt), moderationReason(l10n, state.reason))),
        if (state.canAppeal && until != null) ...[
          Text(l10n.appealOffer(date(until))),
          FilledButton.icon(
            onPressed: () => showAppealSheet(context, subject: subject, id: id),
            icon: const Icon(Icons.rate_review_outlined),
            label: Text(l10n.appealAction),
          ),
        ] else
          Text(switch (state.status) {
            'open' when asked != null => l10n.appealOpen(date(asked)),
            'declined' => l10n.appealDeclined,
            null => l10n.appealTooLate,
            _ => l10n.appealClosed,
          }),
      ],
    );
  }
}

Future<void> showAppealSheet(BuildContext context, {required AppealSubject subject, required String id}) =>
    showModalBottomSheet<void>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      builder: (_) => AppealSheet(subject: subject, id: id),
    );

/// The explanation for the person who looks again.
class AppealSheet extends ConsumerStatefulWidget {
  const AppealSheet({super.key, required this.subject, required this.id});

  final AppealSubject subject;
  final String id;

  @override
  ConsumerState<AppealSheet> createState() => _AppealSheetState();
}

class _AppealSheetState extends ConsumerState<AppealSheet> {
  final _text = TextEditingController();
  bool _sending = false;
  String? _error;

  @override
  void initState() {
    super.initState();
    _text.addListener(() => setState(() {}));
  }

  @override
  void dispose() {
    _text.dispose();
    super.dispose();
  }

  Future<void> _send() async {
    final l10n = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    final navigator = Navigator.of(context);
    setState(() {
      _sending = true;
      _error = null;
    });
    try {
      await ref.read(appealRepositoryProvider).appeal(widget.subject, widget.id, _text.text);
      if (mounted) {
        ref.invalidate(appealProvider((widget.subject, widget.id)));
        navigator.pop();
      }

      messenger
        ..hideCurrentSnackBar()
        ..showSnackBar(SnackBar(content: Text(l10n.appealSent)));
    } on Exception catch (e) {
      if (mounted) {
        ref.invalidate(appealProvider((widget.subject, widget.id)));
        setState(() => _error = appealError(l10n, e));
      }
    } finally {
      if (mounted) {
        setState(() => _sending = false);
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    const max = AppealRepository.maxExplanationLength;

    // No closing (back, swipe or tap outside) while it is being sent.
    return PopScope(
      canPop: !_sending,
      child: SafeArea(
        child: Padding(
          padding: EdgeInsets.only(bottom: MediaQuery.viewInsetsOf(context).bottom),
          child: SingleChildScrollView(
            padding: const EdgeInsets.fromLTRB(Space.l, 0, Space.l, Space.l),
            child: Column(
              mainAxisSize: MainAxisSize.min,
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                Semantics(header: true, child: Text(l10n.appealAction, style: theme.textTheme.titleLarge)),
                const SizedBox(height: Space.m),
                Text(l10n.appealHint),
                const SizedBox(height: Space.m),
                TextField(
                  controller: _text,
                  enabled: !_sending,
                  minLines: 3,
                  maxLines: 8,
                  keyboardType: TextInputType.multiline,
                  textCapitalization: TextCapitalization.sentences,
                  inputFormatters: [const Utf16LengthLimit(max)],
                  decoration: InputDecoration(label: FitText(l10n.appealLabel), border: const OutlineInputBorder()),
                  // Counted as the server counts, see the report sheet.
                  buildCounter: (_, {required currentLength, required isFocused, maxLength}) => Text(
                    '${_text.text.length}/$max',
                    semanticsLabel: l10n.reportDetailsRemaining(max - _text.text.length),
                    style: theme.textTheme.bodySmall,
                  ),
                ),
                if (_error != null) ...[
                  const SizedBox(height: Space.s),
                  Semantics(
                    liveRegion: true,
                    child: Text(_error!, style: TextStyle(color: theme.colorScheme.error)),
                  ),
                ],
                const SizedBox(height: Space.m),
                Row(
                  mainAxisAlignment: MainAxisAlignment.end,
                  children: [
                    TextButton(
                      onPressed: _sending ? null : () => Navigator.of(context).pop(),
                      child: Text(l10n.dialogCancel),
                    ),
                    const SizedBox(width: Space.s),
                    Flexible(
                      child: FilledButton(
                        onPressed: _text.text.trim().isEmpty || _sending ? null : _send,
                        child: _sending
                            ? const SizedBox.square(dimension: 18, child: CircularProgressIndicator(strokeWidth: 2))
                            : Text(l10n.appealSubmit),
                      ),
                    ),
                  ],
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}
