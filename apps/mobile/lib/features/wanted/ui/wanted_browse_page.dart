import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api/api_error_view.dart';
import '../../../core/auth/auth_controller.dart';
import '../../../core/design/large_text.dart';
import '../../../core/design/tokens.dart';
import '../../../core/routing/app_routes.dart';
import '../../../core/widgets/empty_picture.dart';
import '../../../core/widgets/empty_state.dart';
import '../../../core/widgets/fit_text.dart';
import '../../../core/widgets/loading.dart';
import '../../../core/widgets/page_scaffold.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../messages/data/messaging_models.dart';
import '../../reports/data/report_repository.dart';
import '../../reports/ui/report_sheet.dart';
import '../../search/state/search_state.dart';
import '../data/wanted_models.dart';
import '../state/wanted_state.dart';
import 'wanted_labels.dart';
import 'wanted_widgets.dart';

/// Room requests of others (FR-WNT-02), for signed-in users only: advertisers find people looking for a room like
/// theirs, and tenants find roommates. Nothing here is public or shows who posted it.
class WantedBrowsePage extends ConsumerWidget {
  const WantedBrowsePage({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final auth = ref.watch(authControllerProvider);
    Widget scaffold(Widget body) => PageScaffold(
      appBar: AppBar(title: FitText(l10n.wantedBrowseTitle)),
      body: body,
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

    final kinds = ref.watch(wantedKindsProvider);
    final results = ref.watch(wantedBrowseProvider);
    // All kinds visible at once (they wrap), so no filter hides off-screen.
    final filters = Padding(
      padding: const EdgeInsets.symmetric(horizontal: Space.l, vertical: Space.s),
      child: Wrap(
        spacing: Space.s,
        runSpacing: Space.s,
        children: [
          for (final kind in WantedKind.values)
            FilterChip(
              label: Text(WantedLabels.kind(l10n, kind)),
              selected: kinds.contains(kind),
              onSelected: (_) => ref.read(wantedKindsProvider.notifier).toggle(kind),
            ),
        ],
      ),
    );

    // With large text the filters scroll with the list instead of taking most of the screen.
    final inList = isLargeText(context) && (results.value?.items.isNotEmpty ?? false) && !results.hasError;

    final body = switch (results) {
      // A page can be empty while more follow (requests whose listing went offline are left out by the server).
      AsyncData(:final value) when value.items.isEmpty && !value.hasMore => EmptyState(
        scene: EmptyScene.notes,
        icon: Icons.person_search_outlined,
        title: l10n.wantedBrowseEmptyTitle,
        message: l10n.wantedBrowseEmptyMessage,
      ),
      AsyncData(:final value) => RefreshIndicator(
        onRefresh: () => ref.refresh(wantedBrowseProvider.future),
        child: ListView(
          padding: const EdgeInsets.only(bottom: Space.xl),
          children: [
            if (inList) filters,
            for (final ad in value.items) WantedCard(ad: ad, onTap: () => context.push(AppRoutes.wantedAd(ad.id))),
            if (value.hasMore)
              Padding(
                padding: const EdgeInsets.all(Space.l),
                child: OutlinedButton(
                  onPressed: value.loadingMore
                      ? null
                      : () async {
                          try {
                            await ref.read(wantedBrowseProvider.notifier).loadMore();
                          } on Exception catch (e) {
                            if (context.mounted) {
                              ScaffoldMessenger.of(context)
                                  .showSnackBar(SnackBar(content: Text(WantedLabels.error(l10n, e))));
                            }
                          }
                        },
                  child: Text(l10n.wantedLoadMore),
                ),
              ),
          ],
        ),
      ),
      AsyncError(:final error) => ApiErrorView(error: error, onRetry: () => ref.invalidate(wantedBrowseProvider)),
      _ => const Loading(),
    };

    return scaffold(
      Column(
        children: [
          if (!inList) filters,
          Expanded(child: body),
        ],
      ),
    );
  }
}

/// One request. For people looking for a room, "Find rooms" runs the same criteria as a search.
class WantedDetailPage extends ConsumerWidget {
  const WantedDetailPage({super.key, required this.id});

  final String id;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final detail = ref.watch(wantedAdProvider(id));
    Widget scaffold(Widget body, {List<Widget>? actions}) => PageScaffold(
      appBar: AppBar(title: FitText(l10n.wantedDetailTitle), actions: actions),
      body: body,
    );

    return switch (detail) {
      AsyncData(:final value) => scaffold(
        actions: [
          // Never on one's own request (the server would refuse it with `report.own_content`).
          if (!value.mine)
            IconButton(
              tooltip: l10n.reportAction,
              icon: const Icon(Icons.flag_outlined),
              onPressed: () => showReportSheet(context, subject: ReportSubject.wantedRequest, subjectId: value.id),
            ),
        ],
        ListView(
          padding: const EdgeInsets.all(Space.l),
          children: [
            WantedSummary(ad: value),
            const SizedBox(height: Space.xl),
            if (value.criteria != null)
              FilledButton.icon(
                onPressed: () {
                  ref.read(searchFilterProvider.notifier).apply(value.criteria!.toSearchFilter());
                  context.go(AppRoutes.results);
                },
                icon: const Icon(Icons.search),
                label: Text(l10n.wantedFindRooms),
              ),
            if (value.linkedListingId != null)
              FilledButton.icon(
                onPressed: () => context.push(AppRoutes.listing(value.linkedListingId!)),
                icon: const Icon(Icons.home_outlined),
                label: Text(l10n.wantedSeeRoom),
              ),
            if (!value.mine && value.contactChannels.contains('in_app_chat')) ...[
              const SizedBox(height: Space.s),
              OutlinedButton.icon(
                onPressed: () => context.push(AppRoutes.newMessage(SubjectKind.wantedRequest.wire, value.id)),
                icon: const Icon(Icons.chat_bubble_outline),
                label: Text(l10n.wantedMessage),
              ),
            ],
            if (value.mine) ...[
              const SizedBox(height: Space.s),
              OutlinedButton.icon(
                onPressed: () => context.push(AppRoutes.myWantedAd(value.id)),
                icon: const Icon(Icons.edit_outlined),
                label: Text(l10n.wantedManage),
              ),
            ],
          ],
        ),
      ),
      AsyncError(:final error) => scaffold(
        actions: [ReportHiddenAdButton(error: error, subject: ReportSubject.wantedRequest, subjectId: id)],
        ApiErrorView(error: error, onRetry: () => ref.invalidate(wantedAdProvider(id))),
      ),
      _ => scaffold(const Loading()),
    };
  }
}

/// Requests one of the advertiser's live listings fits (FR-WNT-02), found with the search rules.
class MatchingRequestsPage extends ConsumerWidget {
  const MatchingRequestsPage({super.key, required this.listingId});

  final String listingId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final matches = ref.watch(matchingRequestsProvider(listingId));
    Widget scaffold(Widget body) => PageScaffold(
      appBar: AppBar(title: FitText(l10n.wantedMatchingTitle)),
      body: body,
    );

    return switch (matches) {
      AsyncData(:final value) when value.isEmpty => scaffold(
        EmptyState(
          scene: EmptyScene.notes,
          icon: Icons.person_search_outlined,
          title: l10n.wantedMatchingEmptyTitle,
          message: l10n.wantedMatchingEmptyMessage,
        ),
      ),
      AsyncData(:final value) => scaffold(
        ListView(
          padding: const EdgeInsets.symmetric(vertical: Space.s),
          children: [
            Padding(
              padding: const EdgeInsets.fromLTRB(Space.l, Space.s, Space.l, Space.s),
              child: Text(l10n.wantedMatchingIntro(value.length)),
            ),
            for (final ad in value) WantedCard(ad: ad, onTap: () => context.push(AppRoutes.wantedAd(ad.id))),
          ],
        ),
      ),
      AsyncError(:final error) => scaffold(
        ApiErrorView(error: error, onRetry: () => ref.invalidate(matchingRequestsProvider(listingId))),
      ),
      _ => scaffold(const Loading()),
    };
  }
}
