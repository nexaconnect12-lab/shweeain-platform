import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api/api_error_view.dart';
import '../../../core/auth/auth_controller.dart';
import '../../../core/design/large_text.dart';
import '../../../core/design/tokens.dart';
import '../../../core/design/typography.dart';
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
import 'thread_page.dart' show pinConversation;

/// The Messages tab (FR-MSG-01): conversations about listings and room requests with unread counts, the pinned ones
/// first, then newest first.
/// Live while open; refreshed on a timer when the live connection is not available.
class ConversationsPage extends ConsumerStatefulWidget {
  const ConversationsPage({super.key});

  @override
  ConsumerState<ConversationsPage> createState() => _ConversationsPageState();
}

class _ConversationsPageState extends ConsumerState<ConversationsPage> {
  Timer? _poll;
  late final AppLifecycleListener _lifecycle = AppLifecycleListener(onResume: _catchUp);

  void _catchUp() {
    if (ref.read(authControllerProvider).signedIn) {
      unawaited(ref.read(conversationsProvider.notifier).refresh());
      ref.invalidate(messagingUnreadProvider);
    }
  }

  @override
  void initState() {
    super.initState();
    _lifecycle;
    _poll = Timer.periodic(messagingPollInterval, (_) {
      if (appIsVisible() && ref.read(authControllerProvider).signedIn && !ref.read(liveConnectionProvider)) {
        unawaited(ref.read(conversationsProvider.notifier).refresh());
        ref.invalidate(messagingUnreadProvider);
      }
    });
  }

  @override
  void dispose() {
    _poll?.cancel();
    _lifecycle.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final signedIn = ref.watch(authControllerProvider.select((auth) => auth.signedIn));
    // Watched signed in or not: signing out rebuilds the connection, which closes the socket at once.
    ref.watch(liveConnectionProvider);
    ref.listen(liveConnectionProvider, (previous, connected) {
      if (connected && previous == false) {
        _catchUp();
      }
    });

    final conversations = signedIn ? ref.watch(conversationsProvider) : null;

    return PageScaffold(
      appBar: AppBar(
        title: FitText(l10n.messagesTitle),
        actions: [
          if (signedIn)
            IconButton(
              tooltip: l10n.messagesStarredTitle,
              onPressed: () => context.push(AppRoutes.starred),
              icon: const Icon(Icons.star_outline),
            ),
        ],
      ),
      body: switch (conversations) {
        null => EmptyState(
          scene: EmptyScene.chat,
          icon: Icons.chat_bubble_outline,
          title: l10n.accountSignInTitle,
          message: l10n.messagesSignInMessage,
          action: FilledButton(
            onPressed: () => ref.read(authControllerProvider.notifier).signIn(),
            child: Text(l10n.signInButton),
          ),
        ),
        AsyncData(:final value) when value.items.isEmpty => EmptyState(
          scene: EmptyScene.chat,
          icon: Icons.chat_bubble_outline,
          title: l10n.messagesEmptyTitle,
          message: l10n.messagesEmptyMessage,
          action: FilledButton.tonal(onPressed: () => context.go(AppRoutes.search), child: Text(l10n.emptyFindRooms)),
        ),
        AsyncData(:final value) => RefreshIndicator(
          onRefresh: () => ref.read(conversationsProvider.notifier).refresh(),
          child: ListView(
            children: [
              for (final c in value.items) _ConversationTile(conversation: c),
              if (value.nextCursor != null)
                Padding(
                  padding: const EdgeInsets.all(Space.l),
                  child: OutlinedButton(
                    onPressed: () => ref.read(conversationsProvider.notifier).loadMore(),
                    child: Text(l10n.messagesLoadMore),
                  ),
                ),
            ],
          ),
        ),
        AsyncError(:final error) => ApiErrorView(error: error, onRetry: () => ref.invalidate(conversationsProvider)),
        _ => const Loading(),
      },
    );
  }
}

/// What a conversation is about, in the reader's language.
String conversationTitle(AppLocalizations l10n, Conversation c, String language) =>
    subjectTitle(l10n, c.subjectKind, isStarter: c.isStarter, title: c.title(language));

String subjectTitle(AppLocalizations l10n, SubjectKind kind, {required bool isStarter, required String? title}) =>
    switch (kind) {
      SubjectKind.listing => title ?? l10n.detailUntitled,
      SubjectKind.wantedRequest => isStarter ? l10n.messagesRoomRequest : l10n.messagesYourRoomRequest,
    };

enum _ListAction { pin, hide }

class _ConversationTile extends ConsumerWidget {
  const _ConversationTile({required this.conversation});

  final Conversation conversation;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final language = Localizations.localeOf(context).languageCode;
    final localeName = Localizations.localeOf(context).toLanguageTag();
    final c = conversation;
    final unread = c.unread > 0;
    final preview = c.lastMessageDeleted
        ? l10n.messagesDeleted
        : c.lastMessage == null
        ? ''
        : (c.lastMessageMine ? l10n.messagesYou(c.lastMessage!) : c.lastMessage!);
    final at = c.lastMessageAt.toLocal();
    final now = DateTime.now();
    final time = Text(
      at.year == now.year && at.month == now.month && at.day == now.day
          ? Formatters.time(at, localeName)
          : Formatters.date(at, localeName),
      style: theme.textTheme.bodySmall,
    );
    final when = c.pinned
        ? Row(
            mainAxisSize: MainAxisSize.min,
            children: [
              Icon(
                Icons.push_pin,
                size: 16,
                color: theme.colorScheme.onSurfaceVariant,
                semanticLabel: l10n.messagesPinned,
              ),
              const SizedBox(width: Space.xs),
              time,
            ],
          )
        : time;

    // With large text the time moves under the title: next to it, it would push the texts off the row.
    final large = isLargeText(context);
    final badge = unread
        ? ExcludeSemantics(
            child: Badge.count(count: c.unread, backgroundColor: theme.colorScheme.primary),
          )
        : null;
    return Semantics(
      label: unread ? l10n.messagesUnread(c.unread) : null,
      child: ListTile(
        leading: CircleAvatar(
          child: Icon(c.subjectKind == SubjectKind.listing ? Icons.home_outlined : Icons.person_search_outlined),
        ),
        title: Text(
          conversationTitle(l10n, c, language),
          maxLines: large ? null : 1,
          overflow: large ? null : TextOverflow.ellipsis,
          style: unread ? withWeight(Theme.of(context).textTheme.bodyLarge!, FontWeight.w600) : null,
        ),
        subtitle: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            if (large) when,
            Text(preview, maxLines: 2, overflow: TextOverflow.ellipsis),
          ],
        ),
        trailing: large
            ? badge
            : Column(
                mainAxisAlignment: MainAxisAlignment.center,
                crossAxisAlignment: CrossAxisAlignment.end,
                children: [
                  when,
                  if (badge != null) ...[const SizedBox(height: Space.xs), badge],
                ],
              ),
        onTap: () => context.push(AppRoutes.conversation(c.id)),
        onLongPress: () => _actions(context, ref),
      ),
    );
  }

  Future<void> _actions(BuildContext context, WidgetRef ref) async {
    final l10n = AppLocalizations.of(context);
    final pinned = conversation.pinned;
    final action = await showModalBottomSheet<_ListAction>(
      context: context,
      builder: (sheet) => SafeArea(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            ListTile(
              leading: Icon(pinned ? Icons.push_pin : Icons.push_pin_outlined),
              title: Text(pinned ? l10n.messagesUnpin : l10n.messagesPin),
              onTap: () => Navigator.of(sheet).pop(_ListAction.pin),
            ),
            ListTile(
              leading: const Icon(Icons.visibility_off_outlined),
              title: Text(l10n.messagesHide),
              onTap: () => Navigator.of(sheet).pop(_ListAction.hide),
            ),
          ],
        ),
      ),
    );
    if (action == null || !context.mounted) {
      return;
    }

    if (action == _ListAction.pin) {
      final list = ref.read(conversationsProvider.notifier);
      return pinConversation(context, () => list.pin(conversation, pinned: !pinned));
    }

    final messenger = ScaffoldMessenger.of(context);
    try {
      await ref.read(conversationsProvider.notifier).hide(conversation.id);
      messenger.showSnackBar(SnackBar(content: Text(l10n.messagesHidden)));
    } on Exception {
      messenger.showSnackBar(SnackBar(content: Text(l10n.errorServerMessage)));
    }
  }
}

/// The Messages tab icon with the number of unread messages, refreshed when the app comes back to the foreground.
class MessagesTabIcon extends ConsumerStatefulWidget {
  const MessagesTabIcon({super.key, required this.selected});

  final bool selected;

  @override
  ConsumerState<MessagesTabIcon> createState() => _MessagesTabIconState();
}

class _MessagesTabIconState extends ConsumerState<MessagesTabIcon> {
  late final AppLifecycleListener _lifecycle = AppLifecycleListener(
    onResume: () => ref.invalidate(messagingUnreadProvider),
  );

  @override
  void initState() {
    super.initState();
    _lifecycle;
  }

  @override
  void dispose() {
    _lifecycle.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final selected = widget.selected;
    final unread = ref.watch(messagingUnreadProvider).value ?? 0;
    return Semantics(
      label: unread > 0 ? AppLocalizations.of(context).messagesUnread(unread) : null,
      excludeSemantics: true,
      child: Badge.count(
        count: unread,
        isLabelVisible: unread > 0,
        child: Icon(selected ? Icons.chat_bubble : Icons.chat_bubble_outline),
      ),
    );
  }
}
