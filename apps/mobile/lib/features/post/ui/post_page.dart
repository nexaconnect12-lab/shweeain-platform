import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api/api_error_view.dart';
import '../../../core/auth/auth_controller.dart';
import '../../../core/design/tokens.dart';
import '../../../core/format/formatters.dart';
import '../../../core/routing/app_routes.dart';
import '../../../core/widgets/adaptive_dialog.dart';
import '../../../core/widgets/empty_state.dart';
import '../../../core/widgets/fit_text.dart';
import '../../../core/widgets/loading.dart';
import '../../../core/widgets/page_scaffold.dart';
import '../../../core/widgets/reload_when_shown.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../advertiser/state/advertiser_state.dart';
import '../../search/data/search_repository.dart' show searchCountry;
import '../data/post_models.dart';
import '../data/post_repository.dart';
import '../state/post_state.dart';
import 'post_labels.dart';
import 'wizard_widgets.dart';

/// The Post tab (FR-LST-01, FR-LST-02): sign in, finish the advertiser profile, then start an ad or resume a draft.
class PostPage extends ConsumerStatefulWidget {
  const PostPage({super.key});

  @override
  ConsumerState<PostPage> createState() => _PostPageState();
}

class _PostPageState extends ConsumerState<PostPage> {
  bool _creating = false;

  Future<void> _create() async {
    final l10n = AppLocalizations.of(context);
    setState(() => _creating = true);
    try {
      final draft = await ref.read(postRepositoryProvider).create(DraftData({'countryCode': searchCountry}));
      ref.invalidate(draftListProvider);
      if (mounted) {
        await context.push(AppRoutes.draft(draft.id));
      }
    } on Exception catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(PostLabels.error(l10n, e))));
      }
    } finally {
      if (mounted) {
        setState(() => _creating = false);
      }
    }
  }

  Future<void> _delete(DraftSummary draft) async {
    final l10n = AppLocalizations.of(context);
    final confirmed = await showConfirmDialog(
      context,
      title: l10n.draftDeleteTitle,
      message: l10n.draftDeleteMessage,
      cancelLabel: l10n.dialogCancel,
      confirmLabel: l10n.draftDeleteButton,
      destructive: true,
    );
    if (!confirmed || !mounted) {
      return;
    }

    try {
      await ref.read(postRepositoryProvider).delete(draft.id);
    } on Exception catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(PostLabels.error(l10n, e))));
      }
    }

    ref.invalidate(draftListProvider);
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final auth = ref.watch(authControllerProvider);
    Widget scaffold(Widget body, {Widget? button}) => PageScaffold(
      appBar: AppBar(title: FitText(l10n.postTitle)),
      body: body,
      floatingActionButton: button,
    );

    // With their names: as icons at the top nobody found them.
    final own = [
      for (final (icon, title, page) in [
        (Icons.list_alt_outlined, l10n.myAdsTitle, AppRoutes.myAds),
        (Icons.person_search_outlined, l10n.myWantedTitle, AppRoutes.myWanted),
      ])
        ListTile(
          leading: Icon(icon),
          title: Text(title),
          trailing: const Icon(Icons.chevron_right),
          onTap: () => context.push(page),
        ),
    ];

    if (!auth.signedIn) {
      return scaffold(
        EmptyState(
          icon: Icons.lock_outline,
          title: l10n.accountSignInTitle,
          message: l10n.postSignInMessage,
          action: FilledButton(
            onPressed: auth.busy ? null : () => ref.read(authControllerProvider.notifier).signIn(),
            child: Text(l10n.signInButton),
          ),
        ),
      );
    }

    final advertiser = ref.watch(advertiserControllerProvider);
    if (advertiser case AsyncData(:final value) when value == null || !value.readyToPublish) {
      return scaffold(
        EmptyState(
          icon: Icons.badge_outlined,
          title: l10n.postAdvertiserTitle,
          message: l10n.postAdvertiserMessage,
          action: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              FilledButton(onPressed: () => context.go(AppRoutes.advertiser), child: Text(l10n.postAdvertiserButton)),
              const SizedBox(height: Space.s),
              TextButton(onPressed: () => context.push(AppRoutes.myWanted), child: Text(l10n.wantedPostInstead)),
              const SizedBox(height: Space.s),
              ...own,
            ],
          ),
        ),
      );
    }

    if (advertiser case AsyncError(:final error)) {
      return scaffold(ApiErrorView(error: error, onRetry: () => ref.invalidate(advertiserControllerProvider)));
    }

    if (advertiser is! AsyncData) {
      return scaffold(const Loading());
    }

    final drafts = ref.watch(draftListProvider).keepingData;
    final button = FloatingActionButton.extended(
      onPressed: _creating ? null : _create,
      icon: const Icon(Icons.add),
      label: Text(l10n.postNewAd),
    );

    return switch (drafts) {
      AsyncData(:final value) when value.isEmpty => scaffold(
        EmptyState(
          icon: Icons.add_home_outlined,
          title: l10n.postEmptyTitle,
          message: l10n.postEmptyMessage,
          action: Column(children: own),
        ),
        button: button,
      ),
      AsyncData(:final value) => scaffold(
        RefreshIndicator(
          onRefresh: () => tellWhenReloadFails(context, ref.refresh(draftListProvider.future)),
          child: ListView(
            padding: const EdgeInsets.only(bottom: Space.xxxl * 2),
            children: [
              ...own,
              const Divider(height: 1),
              Padding(
                padding: const EdgeInsets.fromLTRB(Space.l, Space.l, Space.l, Space.s),
                child: Text(l10n.draftsTitle, style: Theme.of(context).textTheme.titleMedium),
              ),
              for (final draft in value)
                ListTile(
                  leading: SizedBox.square(dimension: 56, child: PhotoThumbnail(id: draft.coverPhotoId)),
                  title: Text(
                    (l10n.localeName == 'my' ? draft.titleMy ?? draft.titleEn : draft.titleEn ?? draft.titleMy) ??
                        l10n.draftUntitled,
                  ),
                  subtitle: Text(l10n.draftSavedAt(Formatters.date(draft.updatedAt.toLocal(), l10n.localeName))),
                  onTap: () => context.push(AppRoutes.draft(draft.id)),
                  trailing: IconButton(
                    tooltip: l10n.draftDeleteButton,
                    icon: const Icon(Icons.delete_outline),
                    onPressed: () => _delete(draft),
                  ),
                ),
            ],
          ),
        ),
        button: button,
      ),
      AsyncError(:final error) => scaffold(
        ApiErrorView(error: error, onRetry: () => ref.invalidate(draftListProvider)),
      ),
      _ => scaffold(const Loading()),
    };
  }
}

/// After publishing: live at once, or waiting for a moderator with the reasons (FR-LST-06).
class PublishedPage extends StatelessWidget {
  const PublishedPage({super.key, required this.result});

  final PublishResult? result;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final result = this.result;
    if (result == null) {
      return PageScaffold(
        appBar: AppBar(),
        body: EmptyState(icon: Icons.check, title: l10n.postTitle, message: ''),
      );
    }

    final reasons = [for (final r in result.reviewReasons) ?PostLabels.reviewReason(l10n, r)];
    return PageScaffold(
      appBar: AppBar(title: FitText(l10n.postTitle), automaticallyImplyLeading: false),
      body: EmptyState(
        icon: result.live ? Icons.celebration_outlined : Icons.hourglass_top_outlined,
        title: result.live ? l10n.publishedLiveTitle : l10n.publishedReviewTitle,
        message: result.live ? l10n.publishedLiveMessage : [l10n.publishedReviewMessage, ...reasons].join('\n'),
        action: Column(
          mainAxisSize: MainAxisSize.min,
          spacing: Space.s,
          children: [
            if (result.live)
              FilledButton(
                onPressed: () => context.go(AppRoutes.listing(result.listingId)),
                child: Text(l10n.publishedViewListing),
              ),
            OutlinedButton(onPressed: () => context.go(AppRoutes.myAds), child: Text(l10n.publishedBackToAds)),
          ],
        ),
      ),
    );
  }
}
