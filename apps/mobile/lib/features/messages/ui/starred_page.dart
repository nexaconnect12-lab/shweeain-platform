import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api/api_error_view.dart';
import '../../../core/design/tokens.dart';
import '../../../core/format/formatters.dart';
import '../../../core/routing/app_routes.dart';
import '../../../core/widgets/empty_picture.dart';
import '../../../core/widgets/empty_state.dart';
import '../../../core/widgets/fit_text.dart';
import '../../../core/widgets/loading.dart';
import '../../../core/widgets/page_scaffold.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../data/messaging_models.dart';
import '../state/messaging_state.dart';
import 'conversations_page.dart' show subjectTitle;

/// The messages the person marked with a star, from all their conversations. A tap opens the conversation there.
class StarredMessagesPage extends ConsumerWidget {
  const StarredMessagesPage({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    return PageScaffold(
      appBar: AppBar(title: FitText(l10n.messagesStarredTitle)),
      body: switch (ref.watch(starredProvider)) {
        AsyncData(:final value) when value.items.isEmpty && value.nextCursor == null => EmptyState(
          scene: EmptyScene.chat,
          icon: Icons.star_outline,
          title: l10n.messagesStarredEmptyTitle,
          message: l10n.messagesStarredEmptyMessage,
        ),
        AsyncData(:final value) => ListView(
          children: [
            for (final s in value.items) _StarredTile(starred: s),
            if (value.nextCursor != null)
              Padding(
                padding: const EdgeInsets.all(Space.l),
                child: OutlinedButton(
                  onPressed: () => ref.read(starredProvider.notifier).loadMore().catchError((Object _) {}),
                  child: Text(l10n.messagesLoadOlder),
                ),
              ),
          ],
        ),
        AsyncError(:final error) => ApiErrorView(error: error, onRetry: () => ref.invalidate(starredProvider)),
        _ => const Loading(),
      },
    );
  }
}

class _StarredTile extends ConsumerWidget {
  const _StarredTile({required this.starred});

  final StarredMessage starred;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final locale = Localizations.localeOf(context);
    final message = starred.message;
    final at = message.sentAt.toLocal();
    final localeName = locale.toLanguageTag();
    return ListTile(
      title: Text(
        message.mine ? l10n.messagesYou(message.body) : message.body,
        maxLines: 4,
        overflow: TextOverflow.ellipsis,
      ),
      subtitle: Text(
        [
          subjectTitle(
            l10n,
            starred.subjectKind,
            isStarter: starred.isStarter,
            title: starred.title(locale.languageCode),
          ),
          '${Formatters.date(at, localeName)} ${Formatters.time(at, localeName)}',
        ].join(' · '),
        style: theme.textTheme.bodySmall,
      ),
      trailing: IconButton(
        tooltip: l10n.messagesUnstar,
        icon: Icon(Icons.star, color: theme.colorScheme.primary),
        onPressed: () async {
          final messenger = ScaffoldMessenger.of(context);
          try {
            await ref.read(starredProvider.notifier).remove(message);
          } on Exception {
            messenger.showSnackBar(SnackBar(content: Text(l10n.messagesActionFailed)));
          }
        },
      ),
      onTap: () async {
        await context.push(AppRoutes.conversation(message.conversationId, at: message.seq));
        if (context.mounted) {
          ref.invalidate(starredProvider); // stars may have changed there
        }
      },
    );
  }
}
