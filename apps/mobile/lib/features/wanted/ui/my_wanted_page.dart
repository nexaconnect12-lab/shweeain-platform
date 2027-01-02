import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api/api_error_view.dart';
import '../../../core/auth/auth_controller.dart';
import '../../../core/design/tokens.dart';
import '../../../core/format/formatters.dart';
import '../../../core/routing/app_routes.dart';
import '../../../core/widgets/adaptive_dialog.dart';
import '../../../core/widgets/empty_picture.dart';
import '../../../core/widgets/empty_state.dart';
import '../../../core/widgets/fit_text.dart';
import '../../../core/widgets/loading.dart';
import '../../../core/widgets/page_scaffold.dart';
import '../../../core/widgets/reload_when_shown.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../appeals/data/appeal_repository.dart';
import '../../appeals/ui/appeal_section.dart';
import '../data/wanted_models.dart';
import '../data/wanted_repository.dart';
import '../state/wanted_state.dart';
import 'wanted_labels.dart';
import 'wanted_widgets.dart';

/// The signed-in user's own requests (Phase 15), with a button to post a new one. No advertiser profile is needed.
class MyWantedPage extends ConsumerWidget {
  const MyWantedPage({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final auth = ref.watch(authControllerProvider);
    Widget scaffold(Widget body, {bool button = false}) => PageScaffold(
      appBar: AppBar(
        title: FitText(l10n.myWantedTitle),
        actions: [
          IconButton(
            onPressed: () => context.push(AppRoutes.wanted),
            tooltip: l10n.wantedBrowseTitle,
            icon: const Icon(Icons.travel_explore),
          ),
        ],
      ),
      body: body,
      floatingActionButton: button
          ? FloatingActionButton.extended(
              onPressed: () => context.push(AppRoutes.newWanted),
              icon: const Icon(Icons.add),
              label: Text(l10n.wantedNew),
            )
          : null,
    );

    if (!auth.signedIn) {
      return scaffold(
        EmptyState(
          icon: Icons.lock_outline,
          title: l10n.accountSignInTitle,
          message: l10n.wantedSignInMessage,
          action: FilledButton(
            onPressed: auth.busy ? null : () => ref.read(authControllerProvider.notifier).signIn(),
            child: Text(l10n.signInButton),
          ),
        ),
      );
    }

    return switch (ref.watch(myWantedProvider).keepingData) {
      AsyncData(:final value) when value.isEmpty => scaffold(
        EmptyState(
          scene: EmptyScene.notes,
          icon: Icons.person_search_outlined,
          title: l10n.myWantedEmptyTitle,
          message: l10n.myWantedEmptyMessage,
        ),
        button: true,
      ),
      AsyncData(:final value) => scaffold(
        RefreshIndicator(
          onRefresh: () => tellWhenReloadFails(context, ref.refresh(myWantedProvider.future)),
          child: ListView(
            padding: const EdgeInsets.only(top: Space.s, bottom: Space.xxxl * 2),
            children: [
              for (final mine in value)
                WantedCard(
                  ad: mine.ad,
                  onTap: () => context.push(AppRoutes.myWantedAd(mine.ad.id)),
                  trailing: Chip(label: Text(WantedLabels.ownState(l10n, mine))),
                ),
            ],
          ),
        ),
        button: true,
      ),
      AsyncError(:final error) => scaffold(ApiErrorView(error: error, onRetry: () => ref.invalidate(myWantedProvider))),
      _ => scaffold(const Loading()),
    };
  }
}

/// One of the user's requests with what they may do now (the server lists the allowed commands).
class MyWantedAdPage extends ConsumerStatefulWidget {
  const MyWantedAdPage({super.key, required this.id});

  final String id;

  @override
  ConsumerState<MyWantedAdPage> createState() => _MyWantedAdPageState();
}

class _MyWantedAdPageState extends ConsumerState<MyWantedAdPage> {
  bool _busy = false;

  Future<void> _run(Future<void> Function(WantedRepository repository) action, {String? done}) async {
    final l10n = AppLocalizations.of(context);
    setState(() => _busy = true);
    try {
      await action(ref.read(wantedRepositoryProvider));
      if (mounted && done != null) {
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(done)));
      }
    } on Exception catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(WantedLabels.error(l10n, e))));
      }
    } finally {
      refreshMyWanted(ref, widget.id);
      if (mounted) {
        setState(() => _busy = false);
      }
    }
  }

  Future<void> _repost(MyWantedAd mine) async {
    final l10n = AppLocalizations.of(context);
    DateTime? moveIn;
    if (mine.ad.kind.isDemand) {
      final today = DateUtils.dateOnly(DateTime.now());
      final current = mine.ad.criteria?.moveIn;
      moveIn = await showDatePicker(
        context: context,
        helpText: l10n.wantedRepostMoveIn,
        initialDate: current != null && !current.isBefore(today) ? current : today,
        firstDate: today,
        lastDate: today.add(const Duration(days: 365)),
      );
      if (moveIn == null) {
        return;
      }
    }

    await _run((r) => r.repost(widget.id, moveIn: moveIn), done: l10n.wantedReposted);
  }

  Future<void> _delete() async {
    final l10n = AppLocalizations.of(context);
    final confirmed = await showConfirmDialog(
      context,
      title: l10n.wantedDeleteTitle,
      message: l10n.wantedDeleteMessage,
      cancelLabel: l10n.dialogCancel,
      confirmLabel: l10n.wantedDelete,
      destructive: true,
    );
    if (!confirmed || !mounted) {
      return;
    }

    setState(() => _busy = true);
    try {
      await ref.read(wantedRepositoryProvider).delete(widget.id);
      ref.invalidate(myWantedProvider);
      if (mounted) {
        context.pop();
      }
    } on Exception catch (e) {
      if (mounted) {
        setState(() => _busy = false);
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(WantedLabels.error(l10n, e))));
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    Widget scaffold(Widget body) => PageScaffold(
      appBar: AppBar(title: FitText(l10n.myWantedTitle)),
      body: body,
    );

    return switch (ref.watch(myWantedAdProvider(widget.id)).keepingData) {
      AsyncData(:final value) => scaffold(_body(l10n, value)),
      AsyncError(:final error) => scaffold(
        ApiErrorView(error: error, onRetry: () => ref.invalidate(myWantedAdProvider(widget.id))),
      ),
      _ => scaffold(const Loading()),
    };
  }

  Widget _body(AppLocalizations l10n, MyWantedAd mine) {
    final theme = Theme.of(context);
    final enabled = !_busy;
    final repostAt = mine.repostAvailableAt;
    final notes = <String>[
      if (mine.state == 'active' && mine.expiresAt != null)
        l10n.wantedExpiresOn(Formatters.date(mine.expiresAt!.toLocal(), l10n.localeName)),
      if (mine.state == 'pending_review') l10n.adPendingMessage,
      if (mine.state == 'rejected') l10n.adRejectedMessage,
      if (mine.state == 'paused') l10n.wantedPausedMessage,
      for (final reason in mine.reviewReasons) ?WantedLabels.reviewReason(l10n, reason),
      if (!mine.allows('repost') && repostAt != null && repostAt.isAfter(DateTime.now()))
        l10n.adRepostAvailableOn(Formatters.date(repostAt.toLocal(), l10n.localeName)),
    ];

    final actions = <Widget>[
      if (mine.allows('repost'))
        FilledButton.icon(
          onPressed: enabled ? () => _repost(mine) : null,
          icon: const Icon(Icons.refresh),
          label: Text(l10n.wantedRepost),
        ),
      if (mine.allows('resubmit'))
        FilledButton.icon(
          onPressed: enabled ? () => _run((r) => r.command(widget.id, WantedCommand.resubmit)) : null,
          icon: const Icon(Icons.send_outlined),
          label: Text(WantedLabels.command(l10n, WantedCommand.resubmit)),
        ),
      if (mine.allows('edit'))
        OutlinedButton.icon(
          onPressed: enabled ? () => context.push(AppRoutes.editWanted(widget.id)) : null,
          icon: const Icon(Icons.edit_outlined),
          label: Text(l10n.wantedEdit),
        ),
      for (final command in const [WantedCommand.pause, WantedCommand.resume, WantedCommand.markFound])
        if (mine.allows(command.apiValue))
          OutlinedButton(
            onPressed: enabled ? () => _run((r) => r.command(widget.id, command)) : null,
            child: Text(WantedLabels.command(l10n, command)),
          ),
      if (mine.allows('archive'))
        TextButton.icon(
          onPressed: enabled ? () => _run((r) => r.command(widget.id, WantedCommand.archive)) : null,
          icon: const Icon(Icons.archive_outlined),
          label: Text(WantedLabels.command(l10n, WantedCommand.archive)),
        ),
      if (mine.allows('delete'))
        TextButton.icon(
          onPressed: enabled ? _delete : null,
          style: TextButton.styleFrom(foregroundColor: theme.colorScheme.error),
          icon: const Icon(Icons.delete_outline),
          label: Text(l10n.wantedDelete),
        ),
    ];

    return RefreshIndicator(
      onRefresh: () {
        ref.invalidate(appealProvider((AppealSubject.wantedRequest, widget.id)));
        return tellWhenReloadFails(context, ref.refresh(myWantedAdProvider(widget.id).future));
      },
      child: ListView(
        padding: const EdgeInsets.all(Space.l),
        children: [
          Row(children: [Chip(label: Text(WantedLabels.ownState(l10n, mine)))]),
          for (final note in notes)
            Padding(
              padding: const EdgeInsets.only(top: Space.s),
              child: Text(note, style: theme.textTheme.bodyMedium),
            ),
          if (mine.removedAt != null) ...[
            const SizedBox(height: Space.s),
            AppealSection(subject: AppealSubject.wantedRequest, id: mine.ad.id),
          ],
          const SizedBox(height: Space.l),
          Wrap(spacing: Space.s, runSpacing: Space.s, children: actions),
          const Divider(height: Space.xxl),
          WantedSummary(ad: mine.ad),
        ],
      ),
    );
  }
}
