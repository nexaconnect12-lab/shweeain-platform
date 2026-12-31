import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/design/tokens.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../data/messaging_models.dart';
import '../state/messaging_state.dart';
import 'thread_page.dart' show messagingError;

/// What a long press on a message offers: a reaction, reply, a star, copy and deleting; for the person's own messages also
/// editing for a short time and deleting for everyone. Without [canSend] (a block, a closed account) only a star,
/// copying and deleting; a message deleted for everyone can only be removed here.
Future<void> showMessageActions(
  BuildContext context,
  WidgetRef ref,
  ChatMessage message, {
  required bool canSend,
  required ValueChanged<ChatMessage> onReply,
  required ValueChanged<ChatMessage> onEdit,
  required ValueChanged<ChatMessage> onDeleted,
}) async {
  final l10n = AppLocalizations.of(context);
  final messenger = ScaffoldMessenger.of(context);
  final thread = ref.read(threadProvider(message.conversationId).notifier);
  final action = await showModalBottomSheet<Object>(
    context: context,
    showDragHandle: true,
    isScrollControlled: true,
    useSafeArea: true,
    // Above everything, also a message still shown at the bottom ("Copied").
    useRootNavigator: true,
    builder: (_) => _MessageActions(message: message, canSend: canSend),
  );
  if (!context.mounted) {
    return;
  }

  switch (action) {
    case final MessageReaction reaction:
      try {
        await thread.react(message, reaction == message.myReaction ? null : reaction);
      } on Exception catch (e) {
        messenger.showSnackBar(SnackBar(content: Text(_error(l10n, e))));
      }
    case _Choice.reply:
      onReply(message);
    case _Choice.edit:
      onEdit(message);
    case _Choice.star:
      try {
        await thread.star(message, starred: !message.starred);
      } on Exception catch (e) {
        messenger.showSnackBar(SnackBar(content: Text(_error(l10n, e))));
      }
    case _Choice.copy:
      await Clipboard.setData(ClipboardData(text: message.body));
      messenger.showSnackBar(SnackBar(content: Text(l10n.contactCopied)));
    case _Choice.deleteForMe || _Choice.deleteForAll:
      final forAll = action == _Choice.deleteForAll;
      final confirmed = await showDialog<bool>(
        context: context,
        builder: (dialog) => AlertDialog(
          title: Text(forAll ? l10n.messagesDeleteAllTitle : l10n.messagesDeleteTitle),
          content: Text(forAll ? l10n.messagesDeleteAllMessage : l10n.messagesDeleteMessage),
          actions: [
            TextButton(onPressed: () => Navigator.of(dialog).pop(false), child: Text(l10n.dialogCancel)),
            FilledButton(
              onPressed: () => Navigator.of(dialog).pop(true),
              child: Text(forAll ? l10n.messagesDeleteForAll : l10n.messagesDeleteForMe),
            ),
          ],
        ),
      );
      if (confirmed != true || !context.mounted) {
        return;
      }

      try {
        await (forAll ? thread.deleteMessage(message) : thread.hideMessage(message));
        onDeleted(message);
      } on Exception catch (e) {
        messenger.showSnackBar(SnackBar(content: Text(_error(l10n, e))));
      }
  }
}

/// The reasons a message can be refused for; anything else is not about sending.
String _error(AppLocalizations l10n, Exception e) {
  final text = messagingError(l10n, e);
  return text == l10n.messagesSendFailed ? l10n.messagesActionFailed : text;
}

enum _Choice { reply, edit, star, copy, deleteForMe, deleteForAll }

class _MessageActions extends StatelessWidget {
  const _MessageActions({required this.message, required this.canSend});

  final ChatMessage message;
  final bool canSend;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final colors = Theme.of(context).colorScheme;
    final canAnswer = canSend && !message.deleted;
    void choose(Object choice) => Navigator.of(context).pop(choice);
    return SingleChildScrollView(
      child: SafeArea(
        top: false,
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            if (canAnswer)
              Padding(
                padding: const EdgeInsets.fromLTRB(Space.l, 0, Space.l, Space.s),
                child: Wrap(
                  alignment: WrapAlignment.center,
                  spacing: Space.s,
                  children: [
                    for (final r in MessageReaction.values)
                      Semantics(
                        button: true,
                        selected: r == message.myReaction,
                        label: l10n.messagesReactWith(r.emoji),
                        excludeSemantics: true,
                        onTap: () => choose(r),
                        child: Material(
                          color: r == message.myReaction ? colors.primaryContainer : Colors.transparent,
                          shape: const CircleBorder(),
                          clipBehavior: Clip.antiAlias,
                          child: InkWell(
                            onTap: () => choose(r),
                            child: ConstrainedBox(
                              constraints: const BoxConstraints(minWidth: 48, minHeight: 48),
                              child: Center(
                                widthFactor: 1,
                                heightFactor: 1,
                                child: Text(r.emoji, style: const TextStyle(fontSize: 26)),
                              ),
                            ),
                          ),
                        ),
                      ),
                  ],
                ),
              ),
            if (canAnswer)
              ListTile(
                leading: const Icon(Icons.reply),
                title: Text(l10n.messagesReply),
                onTap: () => choose(_Choice.reply),
              ),
            if (canAnswer && message.canEdit(DateTime.now()))
              ListTile(
                leading: const Icon(Icons.edit_outlined),
                title: Text(l10n.messagesEdit),
                onTap: () => choose(_Choice.edit),
              ),
            if (!message.deleted)
              ListTile(
                leading: Icon(message.starred ? Icons.star : Icons.star_outline),
                title: Text(message.starred ? l10n.messagesUnstar : l10n.messagesStar),
                onTap: () => choose(_Choice.star),
              ),
            if (!message.deleted)
              ListTile(
                leading: const Icon(Icons.copy),
                title: Text(l10n.contactCopy),
                onTap: () => choose(_Choice.copy),
              ),
            ListTile(
              leading: const Icon(Icons.delete_outline),
              title: Text(l10n.messagesDeleteForMe),
              onTap: () => choose(_Choice.deleteForMe),
            ),
            if (message.mine && !message.deleted)
              ListTile(
                leading: const Icon(Icons.delete_forever_outlined),
                title: Text(l10n.messagesDeleteForAll),
                onTap: () => choose(_Choice.deleteForAll),
              ),
          ],
        ),
      ),
    );
  }
}

/// The beginning of the answered message, in a bubble and above the text field.
class MessageQuote extends StatelessWidget {
  const MessageQuote({super.key, required this.mine, required this.body, this.deleted = false, this.title});

  final bool mine;
  final String? body;
  final bool deleted;

  /// Said before the text instead of who wrote it.
  final String? title;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final text = body;
    return DecoratedBox(
      decoration: BoxDecoration(
        border: BorderDirectional(start: BorderSide(color: theme.colorScheme.primary, width: 3)),
      ),
      child: Padding(
        padding: const EdgeInsetsDirectional.only(start: Space.s),
        child: Text(
          switch ((text, title)) {
            (null, _) => deleted ? l10n.messagesDeleted : l10n.messagesQuoteDeleted,
            (final text?, final title?) => '$title: $text',
            (final text?, null) => mine ? l10n.messagesYou(text) : l10n.messagesOther(text),
          },
          maxLines: 2,
          overflow: TextOverflow.ellipsis,
          style: theme.textTheme.bodySmall,
        ),
      ),
    );
  }
}

/// Both people's reactions, under the message.
class MessageReactions extends StatelessWidget {
  const MessageReactions({super.key, required this.message});

  final ChatMessage message;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final (mine, other) = (message.myReaction?.emoji, message.otherReaction?.emoji);
    // A container: otherwise screen readers get it as one text with the time below.
    return Semantics(
      container: true,
      child: DecoratedBox(
        decoration: BoxDecoration(
          color: theme.colorScheme.surface,
          border: Border.all(color: theme.colorScheme.outlineVariant),
          borderRadius: BorderRadius.circular(Radii.m),
        ),
        child: Padding(
          padding: const EdgeInsets.symmetric(horizontal: Space.s, vertical: 2),
          child: Text(
            mine != null && mine == other ? '$mine 2' : [?mine, ?other].join(' '),
            semanticsLabel: [
              if (mine != null) l10n.messagesYou(mine),
              if (other != null) l10n.messagesOther(other),
            ].join(', '),
            style: theme.textTheme.bodyMedium,
          ),
        ),
      ),
    );
  }
}
