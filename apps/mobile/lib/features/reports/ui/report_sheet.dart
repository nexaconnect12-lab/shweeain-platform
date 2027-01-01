import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api/api_client.dart';
import '../../../core/auth/auth_controller.dart';
import '../../../core/design/tokens.dart';
import '../../../core/widgets/fit_text.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../data/report_repository.dart';

/// A refused report in words. Unknown codes read as a general failure.
String reportError(AppLocalizations l10n, Object error) => switch (error) {
  ApiException(code: 'report.email_unverified') => l10n.reportErrorUnverified,
  ApiException(code: 'report.own_content') => l10n.reportErrorOwnContent,
  ApiException(code: 'report.account_restricted') => l10n.reportErrorRestricted,
  ApiException(code: 'report.subject_not_found') ||
  ApiException(failure: ApiFailure.notFound) ||
  ApiException(failure: ApiFailure.gone) => l10n.reportErrorNotFound,
  ApiException(code: 'report.daily_limit') => l10n.reportErrorDailyLimit,
  ApiException(code: 'report.details_too_long') => l10n.reportErrorTooLong,
  ApiException(code: 'report.details_invalid_characters') => l10n.reportErrorCharacters,
  ApiException(failure: ApiFailure.rateLimited) => l10n.reportErrorTooFast,
  ApiException(failure: ApiFailure.offline || ApiFailure.timeout) => l10n.errorOfflineMessage,
  _ => l10n.reportErrorFailed,
};

/// "Report this ad": a reason and optional details for the moderation team. Signed out, it asks to sign in first.
/// Sending twice is harmless: the server answers 202 again and the person sees the same thank-you.
Future<void> showReportSheet(BuildContext context, {required ReportSubject subject, required String subjectId}) =>
    showModalBottomSheet<void>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      builder: (_) => ReportSheet(subject: subject, subjectId: subjectId),
    );

/// On the page of an ad that is no longer shown (K-162): the server accepts a report from people who opened its contact
/// details or wrote about it, and tells everyone else that this is not possible. Nothing for other errors.
class ReportHiddenAdButton extends StatelessWidget {
  const ReportHiddenAdButton({super.key, required this.error, required this.subject, required this.subjectId});

  final Object error;
  final ReportSubject subject;
  final String subjectId;

  @override
  Widget build(BuildContext context) => switch (error) {
    ApiException(failure: ApiFailure.gone || ApiFailure.notFound) => IconButton(
      tooltip: AppLocalizations.of(context).reportAction,
      icon: const Icon(Icons.flag_outlined),
      onPressed: () => showReportSheet(context, subject: subject, subjectId: subjectId),
    ),
    _ => const SizedBox.shrink(),
  };
}

class ReportSheet extends ConsumerStatefulWidget {
  const ReportSheet({super.key, required this.subject, required this.subjectId});

  final ReportSubject subject;
  final String subjectId;

  @override
  ConsumerState<ReportSheet> createState() => _ReportSheetState();
}

class _ReportSheetState extends ConsumerState<ReportSheet> {
  final _details = TextEditingController();
  AdReportReason? _reason;
  bool _sending = false;
  String? _error;

  @override
  void dispose() {
    _details.dispose();
    super.dispose();
  }

  Future<void> _send() async {
    final reason = _reason;
    if (reason == null) {
      return;
    }

    final l10n = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    final navigator = Navigator.of(context);
    setState(() {
      _sending = true;
      _error = null;
    });
    try {
      await ref
          .read(reportRepositoryProvider)
          .report(widget.subject, widget.subjectId, reason: reason, details: _details.text);
      // Only close this sheet: if it is already gone, popping would close the page underneath.
      if (mounted) {
        navigator.pop();
      }
      messenger
        ..hideCurrentSnackBar()
        ..showSnackBar(SnackBar(content: Text(l10n.reportSent)));
    } on Exception catch (e) {
      if (mounted) {
        setState(() => _error = reportError(l10n, e));
      }
    } finally {
      if (mounted) {
        setState(() => _sending = false);
      }
    }
  }

  static String _label(AppLocalizations l10n, AdReportReason reason) => switch (reason) {
    AdReportReason.scam => l10n.reportReasonScam,
    AdReportReason.danger => l10n.reportReasonDanger,
    AdReportReason.wrongInformation => l10n.reportReasonWrongInformation,
    AdReportReason.alreadyRented => l10n.reportReasonAlreadyRented,
    AdReportReason.offensive => l10n.reportReasonOffensive,
    AdReportReason.discriminatory => l10n.reportReasonDiscriminatory,
    AdReportReason.other => l10n.reportReasonOther,
  };

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final signedIn = ref.watch(authControllerProvider.select((auth) => auth.signedIn));
    const max = ReportRepository.maxDetailsLength;

    // No closing (back, swipe or tap outside) while the report is being sent.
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
                Semantics(
                  header: true,
                  child: Text(signedIn ? l10n.reportTitle : l10n.reportAction, style: theme.textTheme.titleLarge),
                ),
                const SizedBox(height: Space.m),
                if (!signedIn) ...[
                  Text(l10n.reportSignIn),
                  const SizedBox(height: Space.m),
                  FilledButton(
                    onPressed: () => ref.read(authControllerProvider.notifier).signIn(),
                    child: Text(l10n.signInButton),
                  ),
                ] else ...[
                  RadioGroup<AdReportReason>(
                    groupValue: _reason,
                    onChanged: (v) {
                      if (!_sending) {
                        setState(() => _reason = v);
                      }
                    },
                    child: Column(
                      mainAxisSize: MainAxisSize.min,
                      children: [
                        for (final r in AdReportReason.values)
                          RadioListTile<AdReportReason>(
                            value: r,
                            contentPadding: EdgeInsets.zero,
                            title: Text(_label(l10n, r)),
                          ),
                      ],
                    ),
                  ),
                  const SizedBox(height: Space.s),
                  TextField(
                    controller: _details,
                    enabled: !_sending,
                    minLines: 2,
                    maxLines: 5,
                    keyboardType: TextInputType.multiline,
                    textCapitalization: TextCapitalization.sentences,
                    inputFormatters: [const Utf16LengthLimit(max)],
                    decoration: InputDecoration(
                      label: FitText(l10n.reportDetailsLabel),
                      hintText: l10n.reportDetailsHint,
                      hintMaxLines: 3,
                      border: const OutlineInputBorder(),
                    ),
                    // The server counts UTF-16 code units (as String.length does); Myanmar letters often take several
                    // per visible character, so the counter counts the same way.
                    buildCounter: (_, {required currentLength, required isFocused, maxLength}) => Text(
                      '${_details.text.length}/$max',
                      semanticsLabel: l10n.reportDetailsRemaining(max - _details.text.length),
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
                          onPressed: _reason == null || _sending ? null : _send,
                          child: _sending
                              ? const SizedBox.square(dimension: 18, child: CircularProgressIndicator(strokeWidth: 2))
                              : Text(l10n.reportSubmit),
                        ),
                      ),
                    ],
                  ),
                ],
              ],
            ),
          ),
        ),
      ),
    );
  }
}

/// Keeps text to [max] UTF-16 code units, cutting a paste at a whole visible character.
class Utf16LengthLimit extends TextInputFormatter {
  const Utf16LengthLimit(this.max);

  final int max;

  @override
  TextEditingValue formatEditUpdate(TextEditingValue oldValue, TextEditingValue newValue) {
    if (newValue.text.length <= max) {
      return newValue;
    }

    final kept = StringBuffer();
    for (final c in newValue.text.characters) {
      if (kept.length + c.length > max) {
        break;
      }

      kept.write(c);
    }

    final text = kept.toString();
    return TextEditingValue(
      text: text,
      selection: TextSelection.collapsed(offset: text.length),
    );
  }
}
