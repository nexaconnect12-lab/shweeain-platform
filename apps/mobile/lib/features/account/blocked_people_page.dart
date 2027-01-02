import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/api/api_client.dart';
import '../../core/api/api_error_view.dart';
import '../../core/design/tokens.dart';
import '../../core/format/formatters.dart';
import '../../core/routing/app_routes.dart';
import '../../core/widgets/adaptive_dialog.dart';
import '../../core/widgets/empty_picture.dart';
import '../../core/widgets/empty_state.dart';
import '../../core/widgets/fit_text.dart';
import '../../core/widgets/loading.dart';
import '../../core/widgets/page_scaffold.dart';
import '../../l10n/generated/app_localizations.dart';
import '../messages/data/messaging_models.dart';
import '../messages/state/messaging_state.dart';
import 'data/blocks.dart';

/// "Blocked people": whom the user blocked, and undoing it (K-134).
class BlockedPeoplePage extends ConsumerStatefulWidget {
  const BlockedPeoplePage({super.key});

  @override
  ConsumerState<BlockedPeoplePage> createState() => _BlockedPeoplePageState();
}

class _BlockedPeoplePageState extends ConsumerState<BlockedPeoplePage> {
  /// The block being undone; one at a time.
  String? _working;

  Future<void> _unblock(BlockedPerson person) async {
    final l10n = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    final confirmed = await showConfirmDialog(
      context,
      title: l10n.unblockConfirmTitle,
      message: l10n.unblockConfirmMessage,
      cancelLabel: l10n.dialogCancel,
      confirmLabel: l10n.unblockButton,
    );
    if (!confirmed || !mounted) {
      return;
    }

    setState(() => _working = person.blockId);
    String message;
    try {
      await ref.read(blocksRepositoryProvider).unblock(person.blockId);
      message = l10n.unblockDone;
      if (mounted) {
        // An open conversation shows its message box again.
        ref.invalidate(threadProvider);
        await ref.refresh(blocksProvider.future).then<void>((_) {}, onError: (_) {});
      }
    } on ApiException catch (e) {
      message = switch (e.failure) {
        ApiFailure.offline || ApiFailure.timeout => l10n.errorOfflineMessage,
        ApiFailure.rateLimited => l10n.errorRateLimitedMessage,
        _ => l10n.errorServerMessage,
      };
    }

    if (mounted) {
      setState(() => _working = null);
    }

    if (messenger.mounted) {
      messenger.showSnackBar(SnackBar(content: Text(message)));
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return PageScaffold(
      appBar: AppBar(title: FitText(l10n.blockedTitle)),
      body: switch (ref.watch(blocksProvider)) {
        AsyncData(:final value) when value.isEmpty => EmptyState(
          scene: EmptyScene.chat,
          icon: Icons.block,
          title: l10n.blockedEmptyTitle,
          message: l10n.blockedEmptyMessage,
        ),
        AsyncData(:final value) => ListView(
          padding: const EdgeInsets.all(Space.l),
          children: [
            Text(l10n.blockedMessage),
            for (final person in value) ...[
              const Divider(height: Space.xl * 2),
              _Person(
                key: ValueKey(person.blockId),
                person: person,
                onUnblock: _working == null ? () => _unblock(person) : null,
              ),
            ],
          ],
        ),
        AsyncError(:final error) => ApiErrorView(error: error, onRetry: () => ref.invalidate(blocksProvider)),
        _ => const Loading(),
      },
    );
  }
}

/// What the two talked about and how they met, the day of the block, and the two actions under it.
class _Person extends StatelessWidget {
  const _Person({super.key, required this.person, required this.onUnblock});

  final BlockedPerson person;
  final VoidCallback? onUnblock;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final language = Localizations.localeOf(context).languageCode;
    final c = person.conversation;
    final (title, who) = switch (c) {
      null => (l10n.blockedUnknown, null),
      BlockedConversation(subjectKind: SubjectKind.listing) => (
        c.title(language) ?? l10n.detailUntitled,
        c.isStarter ? l10n.blockedAdvertiser : l10n.blockedWroteAboutAd,
      ),
      BlockedConversation(subjectKind: SubjectKind.wantedRequest) => (
        c.isStarter ? l10n.messagesRoomRequest : l10n.messagesYourRoomRequest,
        c.isStarter ? l10n.blockedSeeker : l10n.blockedWroteAboutRequest,
      ),
    };
    final muted = theme.textTheme.bodyMedium?.copyWith(color: theme.colorScheme.onSurfaceVariant);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(title, style: theme.textTheme.titleMedium),
        if (who != null) Text(who, style: muted),
        Text(l10n.blockedOn(Formatters.date(person.blockedAt.toLocal(), language)), style: muted),
        const SizedBox(height: Space.s),
        Wrap(
          spacing: Space.s,
          runSpacing: Space.s,
          children: [
            FilledButton.tonal(onPressed: onUnblock, child: Text(l10n.unblockButton)),
            if (c != null)
              TextButton(
                onPressed: () => context.push(AppRoutes.conversation(c.id)),
                child: Text(l10n.blockedSeeMessages),
              ),
          ],
        ),
      ],
    );
  }
}
