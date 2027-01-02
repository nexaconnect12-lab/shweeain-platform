import 'dart:async';
import 'dart:math' as math;

import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api/api_client.dart';
import '../../../core/api/api_error_view.dart';
import '../../../core/auth/auth_controller.dart';
import '../../../core/design/large_text.dart';
import '../../../core/design/tokens.dart';
import '../../../core/format/formatters.dart';
import '../../../core/routing/app_routes.dart';
import '../../../core/widgets/fact_row.dart';
import '../../../core/widgets/fit_text.dart';
import '../../../core/widgets/loading.dart';
import '../../../core/widgets/page_scaffold.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../reports/data/report_repository.dart' show ReportSubject;
import '../../reports/ui/report_sheet.dart';
import '../../search/data/search_models.dart' show ListingDetail;
import '../../search/state/search_state.dart';
import '../../search/ui/search_labels.dart';
import '../data/messaging_models.dart';
import '../data/messaging_repository.dart';
import '../data/reply_suggestions.dart';
import '../state/messaging_state.dart';
import 'message_actions.dart';
import 'conversations_page.dart';

/// The longest message the API accepts by default (Messaging:MaxMessageLength), counted like the server counts: in
/// UTF-16 code units, so Myanmar marks and emoji count as the server sees them. The server checks it and answers
/// `messaging.message_too_long` if its setting is lower.
const maxMessageLength = 2000;

/// Stops typing at [maxMessageLength] UTF-16 code units (Flutter's own counter counts characters as people see them).
class _CodeUnitLimit extends TextInputFormatter {
  const _CodeUnitLimit();

  @override
  TextEditingValue formatEditUpdate(TextEditingValue oldValue, TextEditingValue newValue) =>
      newValue.text.length <= maxMessageLength ? newValue : oldValue;
}

/// The message for a refused send or start, from the problem code.
String messagingError(AppLocalizations l10n, Object error) => switch (error) {
  ApiException(code: 'messaging.blocked') => l10n.messagesErrorBlocked,
  ApiException(code: 'messaging.message_offensive') => l10n.messagesErrorOffensive,
  ApiException(code: 'messaging.daily_limit') => l10n.messagesErrorLimit,
  ApiException(code: 'messaging.email_unverified') => l10n.messagesErrorUnverified,
  ApiException(code: 'messaging.own_subject') => l10n.messagesErrorOwnAd,
  ApiException(code: termsRequiredCode) => l10n.termsRequiredMessage,
  ApiException(code: 'messaging.chat_not_offered') => l10n.messagesErrorNotOffered,
  ApiException(code: 'messaging.subject_unavailable') => l10n.messagesErrorUnavailable,
  ApiException(code: 'messaging.account_closing') => l10n.messagesErrorClosing,
  ApiException(code: 'messaging.message_invalid_characters') => l10n.messagesErrorCharacters,
  ApiException(code: 'messaging.message_not_found') => l10n.messagesErrorGone,
  ApiException(code: 'messaging.pin_limit') => l10n.messagesErrorPinLimit,
  ApiException(code: 'messaging.edit_closed') => l10n.messagesErrorEditClosed,
  ApiException(code: 'messaging.message_too_long') => l10n.messagesErrorTooLong,
  ApiException(failure: ApiFailure.rateLimited) => l10n.messagesErrorTooFast,
  _ => l10n.messagesSendFailed,
};

/// Runs [change] (pin or unpin) and says why when it is refused.
Future<void> pinConversation(BuildContext context, Future<void> Function() change) async {
  final l10n = AppLocalizations.of(context);
  final messenger = ScaffoldMessenger.of(context);
  try {
    await change();
  } on Exception catch (e) {
    final text = messagingError(l10n, e);
    messenger.showSnackBar(SnackBar(content: Text(text == l10n.messagesSendFailed ? l10n.messagesActionFailed : text)));
  }
}

/// One conversation (FR-MSG-01, FR-MSG-02): history, a safety notice, sending, read receipts, reporting and blocking.
class ThreadPage extends ConsumerStatefulWidget {
  const ThreadPage({super.key, required this.id, this.at});

  final String id;

  /// The position of a message to show, from the list of starred messages.
  final int? at;

  @override
  ConsumerState<ThreadPage> createState() => _ThreadPageState();
}

class _ThreadPageState extends ConsumerState<ThreadPage> {
  Timer? _poll;

  final _scroll = ScrollController();
  final _targetKey = GlobalKey();

  /// The message the next one answers.
  ChatMessage? _replyTo;

  /// The message being edited; never together with [_replyTo].
  ChatMessage? _editing;

  // Back from the background: catch up (a live connection may have missed events meanwhile).
  late final AppLifecycleListener _lifecycle = AppLifecycleListener(
    onResume: () => unawaited(ref.read(threadProvider(widget.id).notifier).refresh().whenComplete(_markSeen)),
  );

  /// Only what the person can see is read: a message that arrives just as the app leaves the screen stays unread.
  void _markSeen() {
    if (mounted && appIsVisible() && (ref.read(threadProvider(widget.id)).value?.conversation.unread ?? 0) > 0) {
      unawaited(ref.read(threadProvider(widget.id).notifier).markRead());
    }
  }

  /// Loads back to the message and scrolls there. The list builds only what is near the screen, so it goes up screen by
  /// screen until the message is built.
  Future<void> _showMessage(int seq) async {
    try {
      await ref.read(threadProvider(widget.id).future);
      if (!mounted) {
        return;
      }

      final found = await ref.read(threadProvider(widget.id).notifier).loadBackTo(seq);
      if (!mounted) {
        return;
      }

      if (!found) {
        ScaffoldMessenger.of(context)
            .showSnackBar(SnackBar(content: Text(AppLocalizations.of(context).messagesErrorGone)));
        return;
      }
    } on Exception {
      return; // the page says so, or the older messages can be loaded by hand
    }

    while (true) {
      await WidgetsBinding.instance.endOfFrame;
      if (!mounted || !_scroll.hasClients) {
        return;
      }

      if (_targetKey.currentContext case final target?) {
        if (target.mounted) {
          await Scrollable.ensureVisible(target, alignment: 0.5);
        }

        return;
      }

      final position = _scroll.position;
      if (position.pixels >= position.maxScrollExtent) {
        return;
      }

      _scroll.jumpTo(math.min(position.pixels + position.viewportDimension, position.maxScrollExtent));
    }
  }

  @override
  void initState() {
    super.initState();
    if (widget.at case final seq?) {
      unawaited(_showMessage(seq));
    }

    _lifecycle;
    _poll = Timer.periodic(messagingPollInterval, (_) {
      if (appIsVisible() && !ref.read(liveConnectionProvider)) {
        unawaited(ref.read(threadProvider(widget.id).notifier).refresh());
      }
    });
  }

  @override
  void dispose() {
    _poll?.cancel();
    _scroll.dispose();
    _lifecycle.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final language = Localizations.localeOf(context).languageCode;
    ref.watch(liveConnectionProvider);
    // (Re)connected: fetch what arrived while there was no connection.
    ref.listen(liveConnectionProvider, (previous, connected) {
      if (connected && previous == false) {
        unawaited(ref.read(threadProvider(widget.id).notifier).refresh());
      }
    });
    final thread = ref.watch(threadProvider(widget.id));
    // Opening the conversation, and new messages arriving while it is open, mark it read.
    ref.listen(threadProvider(widget.id), (_, _) => _markSeen());

    final value = thread.value;
    return PageScaffold(
      appBar: AppBar(
        title: Text(
          value == null ? l10n.messagesTitle : conversationTitle(l10n, value.conversation, language),
          maxLines: 1,
          overflow: TextOverflow.ellipsis,
        ),
        actions: [if (value != null) _ThreadMenu(conversation: value.conversation)],
      ),
      body: switch (thread) {
        AsyncData(:final value) => LayoutBuilder(
          builder: (context, page) {
            // Would take most of the screen with large text, or beside the keyboard of a phone held sideways.
            final noticeScrolls = isLargeText(context) || page.maxHeight < 160;
            return Column(
              children: [
                if (!noticeScrolls) const SafetyNotice(),
                Expanded(
                  child: _Messages(
                    id: widget.id,
                    state: value,
                    noticeScrolls: noticeScrolls,
                    scroll: _scroll,
                    target: widget.at,
                    targetKey: _targetKey,
                    onReply: (m) => setState(() {
                      _replyTo = m;
                      _editing = null;
                    }),
                    onEdit: (m) => setState(() {
                      _editing = m;
                      _replyTo = null;
                    }),
                    onDeleted: (m) => setState(() {
                      _replyTo = _replyTo?.id == m.id ? null : _replyTo;
                      _editing = _editing?.id == m.id ? null : _editing;
                    }),
                  ),
                ),
                value.conversation.canSend == false
                    ? _CannotSend(text: l10n.messagesCannotSend)
                    : Composer(
                        replyTo: _replyTo,
                        editing: _editing,
                        // Beside the keyboard of a phone held sideways the text field needs the room itself.
                        suggestions: value.messages.isEmpty || page.maxHeight < 240
                            ? null
                            : (use) => _Suggestions(
                                conversation: value.conversation,
                                newest: value.messages.first,
                                use: use,
                              ),
                        onCancel: () => setState(() => _replyTo = _editing = null),
                        onSend: (text) async {
                          final notifier = ref.read(threadProvider(widget.id).notifier);
                          if (_editing case final editing?) {
                            if (text != editing.body) {
                              await notifier.edit(editing, text);
                            }

                            if (mounted && identical(_editing, editing)) {
                              setState(() => _editing = null);
                            }

                            return;
                          }

                          final replyTo = _replyTo;
                          await notifier.send(text, replyTo: replyTo);
                          if (mounted && identical(_replyTo, replyTo)) {
                            setState(() => _replyTo = null);
                          }
                        },
                      ),
              ],
            );
          },
        ),
        AsyncError(:final error) => ApiErrorView(
          error: error,
          onRetry: () => ref.invalidate(threadProvider(widget.id)),
        ),
        _ => const Loading(),
      },
    );
  }
}

class _Messages extends ConsumerWidget {
  const _Messages({
    required this.id,
    required this.state,
    required this.noticeScrolls,
    required this.scroll,
    required this.target,
    required this.targetKey,
    required this.onReply,
    required this.onEdit,
    required this.onDeleted,
  });

  final String id;
  final ThreadState state;

  /// The safety notice then stands above the first message instead of staying at the top.
  final bool noticeScrolls;
  final ScrollController scroll;

  /// The position of the message that was looked for, shown with a frame.
  final int? target;
  final GlobalKey targetKey;
  final ValueChanged<ChatMessage> onReply;
  final ValueChanged<ChatMessage> onEdit;
  final ValueChanged<ChatMessage> onDeleted;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final messages = state.messages;
    // The newest message of mine the other person has read gets "Seen".
    final seen = messages.where((m) => m.mine && m.seq <= state.conversation.otherReadSeq).firstOrNull?.seq;
    final older = state.nextBeforeSeq == null ? 0 : 1;
    final notice = noticeScrolls ? 1 : 0;
    return ListView.builder(
      controller: scroll,
      reverse: true,
      padding: const EdgeInsets.symmetric(horizontal: Space.l, vertical: Space.s),
      itemCount: messages.length + older + notice,
      itemBuilder: (context, index) {
        if (index == messages.length + older) {
          return const SafetyNotice();
        }

        if (index == messages.length) {
          return Center(
            child: TextButton(
              onPressed: () => ref.read(threadProvider(id).notifier).loadOlder().catchError((Object _) {}),
              child: Text(l10n.messagesLoadOlder),
            ),
          );
        }

        final m = messages[index];
        return _Bubble(
          key: m.seq == target ? targetKey : null,
          message: m,
          framed: m.seq == target,
          seen: m.seq == seen,
          newest: index == 0,
          onActions: () => showMessageActions(
            context,
            ref,
            m,
            canSend: state.conversation.canSend != false,
            onReply: onReply,
            onEdit: onEdit,
            onDeleted: onDeleted,
          ),
        );
      },
    );
  }
}

class _Bubble extends StatelessWidget {
  const _Bubble({
    super.key,
    required this.message,
    required this.framed,
    required this.seen,
    required this.newest,
    required this.onActions,
  });

  final ChatMessage message;
  final bool framed;
  final bool seen;

  /// The last message: a screen reader says it when it arrives from the other person.
  final bool newest;
  final VoidCallback onActions;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final localeName = Localizations.localeOf(context).toLanguageTag();
    final mine = message.mine;
    final at = message.sentAt.toLocal();
    final colors = theme.colorScheme;
    final date = '${Formatters.date(at, localeName)} ${Formatters.time(at, localeName)}';
    final when = [date, if (message.edited) l10n.messagesEdited, if (seen) l10n.messagesSeen].join(' · ');
    // Who wrote it shows only by side and colour, so screen readers are told.
    String said(String text) => mine ? l10n.messagesYou(text) : l10n.messagesOther(text);
    return Align(
      alignment: mine ? Alignment.centerRight : Alignment.centerLeft,
      child: ConstrainedBox(
        constraints: BoxConstraints(maxWidth: MediaQuery.sizeOf(context).width * 0.8),
        child: Padding(
          padding: const EdgeInsets.symmetric(vertical: Space.xs),
          child: Column(
            crossAxisAlignment: mine ? CrossAxisAlignment.end : CrossAxisAlignment.start,
            children: [
              Semantics(
                container: true,
                liveRegion: newest && !mine,
                // Heard with the message, so the line below is not one more stop.
                value: [if (message.starred) l10n.messagesStarred, when].join(' · '),
                onLongPressHint: l10n.messagesOptions,
                child: Material(
                  color: message.deleted
                      ? colors.surface
                      : (mine ? colors.primaryContainer : colors.surfaceContainerHighest),
                  shape: RoundedRectangleBorder(
                    borderRadius: BorderRadius.circular(Radii.m),
                    side: framed
                        ? BorderSide(color: colors.primary, width: 2)
                        : (message.deleted ? BorderSide(color: colors.outlineVariant) : BorderSide.none),
                  ),
                  clipBehavior: Clip.antiAlias,
                  child: InkWell(
                    onLongPress: onActions,
                    child: Container(
                      constraints: const BoxConstraints(minWidth: 48, minHeight: 48),
                      padding: const EdgeInsets.symmetric(horizontal: Space.m, vertical: Space.s),
                      child: Column(
                        mainAxisSize: MainAxisSize.min,
                        mainAxisAlignment: MainAxisAlignment.center,
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          if (message.replyTo case final quoted?)
                            Padding(
                              padding: const EdgeInsets.only(bottom: Space.xs),
                              child: MessageQuote(mine: quoted.mine, body: quoted.body, deleted: quoted.deleted),
                            ),
                          if (message.deleted)
                            Text(
                              l10n.messagesDeleted,
                              semanticsLabel: said(l10n.messagesDeleted),
                              style: theme.textTheme.bodyMedium?.copyWith(color: colors.onSurfaceVariant),
                            )
                          else
                            Text(
                              message.body,
                              semanticsLabel: said(message.body),
                              style: theme.textTheme.bodyLarge?.copyWith(
                                color: mine ? colors.onPrimaryContainer : colors.onSurface,
                              ),
                            ),
                        ],
                      ),
                    ),
                  ),
                ),
              ),
              if (message.myReaction != null || message.otherReaction != null) MessageReactions(message: message),
              Padding(
                padding: const EdgeInsets.only(top: 2),
                child: ExcludeSemantics(
                  child: Row(
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      if (message.starred) ...[
                        Icon(Icons.star, size: 16, color: colors.primary),
                        const SizedBox(width: Space.xs),
                      ],
                      Flexible(
                        child: Text(when, style: theme.textTheme.bodySmall?.copyWith(color: colors.onSurfaceVariant)),
                      ),
                    ],
                  ),
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class _CannotSend extends StatelessWidget {
  const _CannotSend({required this.text});

  final String text;

  @override
  Widget build(BuildContext context) => SafeArea(
    top: false,
    child: Padding(
      padding: const EdgeInsets.all(Space.l),
      child: Text(text, textAlign: TextAlign.center, style: Theme.of(context).textTheme.bodyMedium),
    ),
  );
}

/// Shown above every conversation (FR-MSG-02): the scams people meet when renting.
class SafetyNotice extends StatelessWidget {
  const SafetyNotice({super.key});

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    return Material(
      color: theme.colorScheme.secondaryContainer,
      child: Padding(
        padding: const EdgeInsets.symmetric(horizontal: Space.l, vertical: Space.s),
        child: Row(
          children: [
            Icon(Icons.shield_outlined, size: 20, color: theme.colorScheme.onSecondaryContainer),
            const SizedBox(width: Space.s),
            Expanded(
              child: Text(
                l10n.messagesSafety,
                style: theme.textTheme.bodySmall?.copyWith(color: theme.colorScheme.onSecondaryContainer),
              ),
            ),
          ],
        ),
      ),
    );
  }
}

/// A text field and Send button. The text stays when sending fails.
class Composer extends StatefulWidget {
  const Composer({
    super.key,
    required this.onSend,
    this.controller,
    this.hint,
    this.replyTo,
    this.editing,
    this.suggestions,
    this.onCancel,
  });

  final Future<void> Function(String text) onSend;

  /// For a page that also writes into the field; its owner disposes it.
  final TextEditingController? controller;
  final String? hint;

  /// The message being answered, shown above the field.
  final ChatMessage? replyTo;

  /// The message being edited: its text is in the field, and what was written before comes back afterwards.
  final ChatMessage? editing;

  /// Answers to choose from, offered while nothing is written; gets what puts one into the field.
  final Widget Function(ValueChanged<String> use)? suggestions;

  /// Stops answering or editing.
  final VoidCallback? onCancel;

  @override
  State<Composer> createState() => _ComposerState();
}

class _ComposerState extends State<Composer> {
  late final _controller = widget.controller ?? TextEditingController();
  final _focus = FocusNode();
  bool _sending = false;

  /// Why the last attempt was refused, below the text until it is changed.
  String? _refusal;

  /// What was being written when editing began.
  String _draft = '';

  @override
  void didUpdateWidget(Composer old) {
    super.didUpdateWidget(old);
    final editing = widget.editing;
    if (editing?.id != old.editing?.id) {
      _refusal = null;
      if (old.editing == null) {
        _draft = _controller.text;
      }

      final text = editing?.body ?? _draft;
      _controller.value = TextEditingValue(
        text: text,
        selection: TextSelection.collapsed(offset: text.length),
      );
      if (editing != null) {
        _focus.requestFocus();
      }
    }

    if (widget.replyTo != null && widget.replyTo?.id != old.replyTo?.id) {
      _focus.requestFocus();
    }
  }

  @override
  void dispose() {
    _focus.dispose();
    if (widget.controller == null) {
      _controller.dispose();
    }

    super.dispose();
  }

  /// The person can change the answer and sends it themselves.
  void _use(String answer) {
    _controller.value = TextEditingValue(
      text: answer,
      selection: TextSelection.collapsed(offset: answer.length),
    );
    _focus.requestFocus();
  }

  Future<void> _send() async {
    final text = _controller.text.trim();
    if (text.isEmpty || _sending) {
      return;
    }

    setState(() {
      _sending = true;
      _refusal = null;
    });
    final editing = widget.editing != null;
    try {
      await widget.onSend(text);
      if (!editing) {
        _controller.clear(); // after editing, what was written before is back
      }
    } on Exception catch (e) {
      if (mounted) {
        setState(() => _refusal = messagingError(AppLocalizations.of(context), e));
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
    return SafeArea(
      top: false,
      child: Padding(
        padding: const EdgeInsets.fromLTRB(Space.l, Space.s, Space.s, Space.s),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            if (widget.editing ?? widget.replyTo case final about?)
              Row(
                children: [
                  Expanded(
                    child: MessageQuote(
                      mine: about.mine,
                      body: about.body,
                      title: widget.editing == null ? null : l10n.messagesEditing,
                    ),
                  ),
                  IconButton(
                    tooltip: widget.editing == null ? l10n.messagesCancelReply : l10n.messagesCancelEdit,
                    onPressed: _sending ? null : widget.onCancel,
                    icon: const Icon(Icons.close),
                  ),
                ],
              ),
            if (widget.suggestions case final suggestions? when widget.editing == null)
              ValueListenableBuilder(
                valueListenable: _controller,
                builder: (_, value, _) => value.text.isEmpty ? suggestions(_use) : const SizedBox.shrink(),
              ),
            Row(
              crossAxisAlignment: CrossAxisAlignment.end,
              children: [
                Expanded(
                  child: TextField(
                    controller: _controller,
                    focusNode: _focus,
                    minLines: 1,
                    maxLines: isLargeText(context) ? 3 : 5,
                    inputFormatters: const [_CodeUnitLimit()],
                    textCapitalization: TextCapitalization.sentences,
                    onChanged: (_) => _refusal == null ? null : setState(() => _refusal = null),
                    decoration: InputDecoration(
                      hintText: widget.hint ?? l10n.messagesComposerHint,
                      errorText: _refusal,
                      errorMaxLines: 5,
                    ),
                  ),
                ),
                IconButton(
                  tooltip: widget.editing == null ? l10n.messagesSend : l10n.saveButton,
                  onPressed: _sending ? null : _send,
                  icon: _sending
                      ? const SizedBox.square(dimension: 20, child: CircularProgressIndicator(strokeWidth: 2))
                      : Icon(widget.editing == null ? Icons.send : Icons.check),
                ),
              ],
            ),
          ],
        ),
      ),
    );
  }
}

enum _Action { pin, open, reportAd, report, block }

class _ThreadMenu extends ConsumerWidget {
  const _ThreadMenu({required this.conversation});

  final Conversation conversation;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final listing = conversation.subjectKind == SubjectKind.listing;
    return PopupMenuButton<_Action>(
      tooltip: l10n.messagesMoreActions,
      onSelected: (action) => switch (action) {
        _Action.pin => pinConversation(
          context,
          () => ref.read(threadProvider(conversation.id).notifier).pin(pinned: !conversation.pinned),
        ),
        _Action.open => context.push(
          listing ? AppRoutes.listing(conversation.subjectId) : AppRoutes.wantedAd(conversation.subjectId),
        ),
        _Action.reportAd => showReportSheet(
          context,
          subject: listing ? ReportSubject.listing : ReportSubject.wantedRequest,
          subjectId: conversation.subjectId,
        ),
        _Action.report => _report(context, ref),
        _Action.block => _block(context, ref),
      },
      itemBuilder: (_) => [
        PopupMenuItem(value: _Action.pin, child: Text(conversation.pinned ? l10n.messagesUnpin : l10n.messagesPin)),
        PopupMenuItem(value: _Action.open, child: Text(listing ? l10n.messagesViewListing : l10n.messagesViewRequest)),
        // Also once the ad is paused, rented or deleted: the server accepts it from people who wrote about it (K-162).
        if (conversation.isStarter) PopupMenuItem(value: _Action.reportAd, child: Text(l10n.reportAction)),
        PopupMenuItem(value: _Action.report, child: Text(l10n.messagesReportConversation)),
        if (conversation.canSend != false) PopupMenuItem(value: _Action.block, child: Text(l10n.messagesBlock)),
      ],
    );
  }

  Future<void> _block(BuildContext context, WidgetRef ref) async {
    final l10n = AppLocalizations.of(context);
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (dialog) => AlertDialog(
        title: Text(l10n.messagesBlockConfirmTitle),
        content: Text(l10n.messagesBlockConfirmMessage),
        actions: [
          TextButton(onPressed: () => Navigator.of(dialog).pop(false), child: Text(l10n.dialogCancel)),
          FilledButton(onPressed: () => Navigator.of(dialog).pop(true), child: Text(l10n.messagesBlock)),
        ],
      ),
    );
    if (confirmed != true || !context.mounted) {
      return;
    }

    final messenger = ScaffoldMessenger.of(context);
    try {
      await ref.read(threadProvider(conversation.id).notifier).block();
      messenger.showSnackBar(SnackBar(content: Text(l10n.messagesBlocked)));
    } on Exception {
      messenger.showSnackBar(SnackBar(content: Text(l10n.errorServerMessage)));
    }
  }

  Future<void> _report(BuildContext context, WidgetRef ref) async {
    final l10n = AppLocalizations.of(context);
    final choice = await showDialog<(ReportReason, bool)>(context: context, builder: (_) => const _ReportDialog());
    if (choice == null || !context.mounted) {
      return;
    }

    final messenger = ScaffoldMessenger.of(context);
    try {
      await ref.read(threadProvider(conversation.id).notifier).report(choice.$1, block: choice.$2);
      messenger.showSnackBar(SnackBar(content: Text(l10n.messagesReportSent)));
    } on Exception {
      messenger.showSnackBar(SnackBar(content: Text(l10n.errorServerMessage)));
    }
  }
}

class _ReportDialog extends StatefulWidget {
  const _ReportDialog();

  @override
  State<_ReportDialog> createState() => _ReportDialogState();
}

class _ReportDialogState extends State<_ReportDialog> {
  ReportReason? _reason;
  bool _block = true;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    String label(ReportReason r) => switch (r) {
      ReportReason.spam => l10n.messagesReportSpam,
      ReportReason.scam => l10n.messagesReportScam,
      ReportReason.harassment => l10n.messagesReportHarassment,
      ReportReason.danger => l10n.reportReasonDanger,
      ReportReason.other => l10n.messagesReportOther,
    };
    return AlertDialog(
      title: Text(l10n.messagesReportTitle),
      content: SingleChildScrollView(
        child: RadioGroup<ReportReason>(
          groupValue: _reason,
          onChanged: (v) => setState(() => _reason = v),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              for (final r in ReportReason.values) RadioListTile<ReportReason>(value: r, title: Text(label(r))),
              CheckboxListTile(
                value: _block,
                onChanged: (v) => setState(() => _block = v ?? false),
                title: Text(l10n.messagesReportAlsoBlock),
              ),
            ],
          ),
        ),
      ),
      actions: [
        TextButton(onPressed: () => Navigator.of(context).pop(), child: Text(l10n.dialogCancel)),
        FilledButton(
          onPressed: _reason == null ? null : () => Navigator.of(context).pop((_reason!, _block)),
          child: Text(l10n.messagesReport),
        ),
      ],
    );
  }
}

/// Ready-made sentences for a first message. A tap puts one into the message, a second tap takes it out again; the
/// person can change the text and sends it themselves.
class _Starters extends StatelessWidget {
  const _Starters({required this.kind, required this.subjectId, required this.text});

  final SubjectKind kind;
  final String subjectId;
  final TextEditingController text;

  void _toggle(String sentence) {
    final written = text.text;
    final next = written.contains(sentence)
        ? written.replaceFirst(RegExp(' ?${RegExp.escape(sentence)}'), '').trimLeft()
        : [written.trimRight(), sentence].where((part) => part.isNotEmpty).join(' ');
    if (next.length <= maxMessageLength) {
      text.value = TextEditingValue(
        text: next,
        selection: TextSelection.collapsed(offset: next.length),
      );
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final sentences = switch (kind) {
      SubjectKind.listing => [
        l10n.messagesAskAvailable,
        l10n.messagesAskViewing,
        l10n.messagesAskPeople,
        l10n.messagesAskUtilities,
        l10n.messagesAskCooking,
      ],
      SubjectKind.wantedRequest => [l10n.messagesOfferRoom, l10n.messagesOfferMoveIn, l10n.messagesOfferViewing],
    };
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(
          l10n.messagesStarters,
          style: theme.textTheme.bodyMedium?.copyWith(color: theme.colorScheme.onSurfaceVariant),
        ),
        const SizedBox(height: Space.s),
        ValueListenableBuilder(
          valueListenable: text,
          builder: (_, value, _) => Wrap(
            spacing: Space.s,
            runSpacing: Space.s,
            children: [
              for (final sentence in sentences)
                _Starter(sentence: sentence, chosen: value.text.contains(sentence), onTap: () => _toggle(sentence)),
            ],
          ),
        ),
        if (kind == SubjectKind.listing)
          ValueListenableBuilder(
            valueListenable: text,
            builder: (_, value, _) => _FromTheAd(id: subjectId, chosen: sentences.where(value.text.contains).toSet()),
          ),
      ],
    );
  }
}

/// Label and value as on the ad's page; nothing for what the ad does not say.
Map<ReplyTopic, (String, String)> _adAnswers(AppLocalizations l10n, ListingDetail ad) => {
  if (SearchLabels.deposit(l10n, ad.depositStatus, ad.deposit, months: ad.depositMonths) case final value?)
    ReplyTopic.payment: (l10n.factDeposit, value),
  if ((ad.currentOccupants, ad.maxOccupancy) case (final current?, final max?))
    ReplyTopic.people: (l10n.factOccupancy, l10n.occupancyValue(current, max)),
  if (SearchLabels.utilities(l10n, ad.utilitiesStatus, ad.utilities) case final value?)
    ReplyTopic.utilities: (l10n.factUtilities, value),
  if (SearchLabels.cooking(l10n, ad.cooking) case final value?) ReplyTopic.cooking: (l10n.factCooking, value),
};

/// Up to three answers to the other person's newest message, in one row above the field. A tap puts one into the
/// field; nothing is sent by itself.
class _Suggestions extends ConsumerWidget {
  const _Suggestions({required this.conversation, required this.newest, required this.use});

  final Conversation conversation;
  final ChatMessage newest;
  final ValueChanged<String> use;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    if (newest.mine || newest.deleted) {
      return const SizedBox.shrink();
    }

    final l10n = AppLocalizations.of(context);
    final ownAd = conversation.subjectKind == SubjectKind.listing && !conversation.isStarter;
    final topics = topicsOf(newest.body);
    // Asked for only when the ad may hold the answer.
    final ad = ownAd && topics.any(adTopics.contains)
        ? ref.watch(listingDetailProvider(conversation.subjectId)).value
        : null;
    final answers = suggestReplies(
      l10n,
      topics,
      offersRoom: ownAd || (conversation.subjectKind == SubjectKind.wantedRequest && conversation.isStarter),
      fromAd: {
        if (ad != null)
          for (final MapEntry(key: topic, value: (label, value)) in _adAnswers(l10n, ad).entries)
            topic: '$label: $value',
      },
    );
    return Semantics(
      container: true,
      label: l10n.messagesAnswers,
      explicitChildNodes: true,
      child: SingleChildScrollView(
        scrollDirection: Axis.horizontal,
        padding: const EdgeInsets.only(bottom: Space.s),
        child: Row(
          spacing: Space.s,
          children: [for (final answer in answers) _Starter(sentence: answer, chosen: false, onTap: () => use(answer))],
        ),
      ),
    );
  }
}

/// What the ad itself says about the chosen questions, in the words of its page. Nothing for a question it does not
/// answer, and nothing about visits: only the advertiser knows.
class _FromTheAd extends ConsumerWidget {
  const _FromTheAd({required this.id, required this.chosen});

  final String id;
  final Set<String> chosen;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    // Usually still there from the ad's page; asked for only when a question is chosen.
    final ad = chosen.isEmpty ? null : ref.watch(listingDetailProvider(id)).value;
    if (ad == null) {
      return const SizedBox.shrink();
    }

    final l10n = AppLocalizations.of(context);
    final locale = Localizations.localeOf(context).toLanguageTag();
    final answers = _adAnswers(l10n, ad);
    final facts = [
      if (chosen.contains(l10n.messagesAskAvailable)) ...[
        (
          l10n.factAvailableFrom,
          Formatters.isNow(ad.availableFrom) ? l10n.availableNow : Formatters.date(ad.availableFrom, locale),
        ),
        if (ad.availabilityConfirmedAt case final at?) (l10n.factLastConfirmed, Formatters.date(at.toLocal(), locale)),
      ],
      if (chosen.contains(l10n.messagesAskPeople)) ?answers[ReplyTopic.people],
      if (chosen.contains(l10n.messagesAskUtilities)) ?answers[ReplyTopic.utilities],
      if (chosen.contains(l10n.messagesAskCooking)) ?answers[ReplyTopic.cooking],
    ];
    if (facts.isEmpty) {
      return const SizedBox.shrink();
    }

    final theme = Theme.of(context);
    return Padding(
      padding: const EdgeInsets.only(top: Space.l),
      child: Semantics(
        container: true,
        liveRegion: true,
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(l10n.messagesAdSays, style: theme.textTheme.titleSmall),
            for (final (label, value) in facts) FactRow(label: label, value: value),
            const SizedBox(height: Space.xs),
            Text(
              l10n.messagesAdSaysHint,
              style: theme.textTheme.bodySmall?.copyWith(color: theme.colorScheme.onSurfaceVariant),
            ),
          ],
        ),
      ),
    );
  }
}

/// Looks like a filter chip, but shows a long sentence whole: a chip cuts off wrapped text when the text is large.
class _Starter extends StatelessWidget {
  const _Starter({required this.sentence, required this.chosen, required this.onTap});

  final String sentence;
  final bool chosen;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final colors = theme.colorScheme;
    final color = chosen ? colors.onSecondaryContainer : colors.onSurfaceVariant;
    return Semantics(
      container: true,
      button: true,
      selected: chosen,
      child: Material(
        color: chosen ? colors.secondaryContainer : colors.surface,
        shape: RoundedRectangleBorder(
          borderRadius: BorderRadius.circular(Radii.m),
          side: BorderSide(color: chosen ? colors.secondaryContainer : colors.outline),
        ),
        clipBehavior: Clip.antiAlias,
        child: InkWell(
          onTap: onTap,
          child: ConstrainedBox(
            constraints: const BoxConstraints(minHeight: 48),
            child: Padding(
              padding: const EdgeInsets.symmetric(horizontal: Space.m, vertical: Space.s),
              child: Row(
                mainAxisSize: MainAxisSize.min,
                children: [
                  if (chosen) ...[Icon(Icons.check, size: 18, color: color), const SizedBox(width: Space.s)],
                  Flexible(
                    child: Text(sentence, style: theme.textTheme.labelLarge?.copyWith(color: color)),
                  ),
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }
}

/// Writing about a listing or request: the conversation the person already has about it, with its messages, or a page
/// for the first message. Sending that creates the conversation and opens it.
class NewConversationPage extends ConsumerStatefulWidget {
  const NewConversationPage({super.key, required this.kind, required this.subjectId, this.title});

  final SubjectKind kind;
  final String subjectId;
  final String? title;

  @override
  ConsumerState<NewConversationPage> createState() => _NewConversationPageState();
}

class _NewConversationPageState extends ConsumerState<NewConversationPage> {
  final _text = TextEditingController();

  @override
  void dispose() {
    _text.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final NewConversationPage(:kind, :subjectId, :title) = widget;
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final signedIn = ref.watch(authControllerProvider.select((auth) => auth.signedIn));
    final large = isLargeText(context);
    if (signedIn) {
      final about = startedConversationProvider((kind: kind, subjectId: subjectId));
      switch (ref.watch(about)) {
        case AsyncData(value: final id?):
          return ThreadPage(id: id);
        case AsyncData():
          break;
        case AsyncError(:final error):
          return PageScaffold(
            appBar: AppBar(title: FitText(l10n.messagesNewTitle)),
            body: ApiErrorView(error: error, onRetry: () => ref.invalidate(about)),
          );
        case _:
          return PageScaffold(
            appBar: AppBar(title: FitText(l10n.messagesNewTitle)),
            body: const Loading(),
          );
      }
    }

    return PageScaffold(
      appBar: AppBar(title: FitText(l10n.messagesNewTitle)),
      body: Column(
        children: [
          if (!large) const SafetyNotice(),
          Expanded(
            child: ListView(
              padding: const EdgeInsets.all(Space.l),
              children: [
                if (large) ...[const SafetyNotice(), const SizedBox(height: Space.m)],
                if (title != null) Text(title, style: theme.textTheme.titleMedium),
                const SizedBox(height: Space.s),
                Text(kind == SubjectKind.listing ? l10n.messagesFirstHint : l10n.messagesFirstHintRequest),
                if (signedIn) ...[
                  const SizedBox(height: Space.l),
                  _Starters(kind: kind, subjectId: subjectId, text: _text),
                ],
              ],
            ),
          ),
          if (signedIn)
            Composer(
              controller: _text,
              onSend: (text) async {
                final sent = await ref
                    .read(messagingRepositoryProvider)
                    .start(kind: kind, subjectId: subjectId, body: text);
                ref.invalidate(messagingUnreadProvider);
                if (ref.read(conversationsProvider.exists)) {
                  ref.read(conversationsProvider.notifier).upsert(sent.conversation);
                }

                if (context.mounted) {
                  // Opens it in the Messages tab; the page this was started from keeps its place in its own tab.
                  context.go(AppRoutes.conversation(sent.conversation.id));
                }
              },
            )
          else
            SafeArea(
              top: false,
              child: Padding(
                padding: const EdgeInsets.all(Space.l),
                child: FilledButton(
                  onPressed: () => ref.read(authControllerProvider.notifier).signIn(),
                  child: Text(l10n.signInButton),
                ),
              ),
            ),
        ],
      ),
    );
  }
}
