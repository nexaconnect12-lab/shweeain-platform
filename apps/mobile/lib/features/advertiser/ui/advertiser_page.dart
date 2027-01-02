import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api/api_error_view.dart';
import '../../../core/auth/auth_controller.dart';
import '../../../core/design/tokens.dart';
import '../../../core/routing/app_routes.dart';
import '../../../core/widgets/adaptive_dialog.dart';
import '../../../core/widgets/empty_state.dart';
import '../../../core/widgets/fit_text.dart';
import '../../../core/widgets/loading.dart';
import '../../../core/widgets/page_scaffold.dart';
import '../../../core/widgets/verification_badge.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../data/advertiser_models.dart';
import '../state/advertiser_state.dart';
import 'advertiser_labels.dart';
import 'advertiser_type_page.dart';

/// The advertiser profile (FR-ACC-04, FR-TEN-03): who is advertising, declarations, contacts and what is still
/// missing before posting. Before an advertiser type is chosen, it shows the type form.
class AdvertiserPage extends ConsumerWidget {
  const AdvertiserPage({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final auth = ref.watch(authControllerProvider);
    if (!auth.signedIn) {
      return PageScaffold(
        appBar: AppBar(title: FitText(l10n.advertiserProfileTitle)),
        body: EmptyState(
          icon: Icons.lock_outline,
          title: l10n.accountSignInTitle,
          message: l10n.signInRequiredMessage,
          action: FilledButton(
            onPressed: auth.busy ? null : () => ref.read(authControllerProvider.notifier).signIn(),
            child: Text(l10n.signInButton),
          ),
        ),
      );
    }

    final profile = ref.watch(advertiserControllerProvider);
    return switch (profile) {
      AsyncData(value: null) => const AdvertiserTypePage(initial: null),
      AsyncData(:final value?) => _Overview(profile: value),
      AsyncError(:final error) => PageScaffold(
        appBar: AppBar(title: FitText(l10n.advertiserProfileTitle)),
        body: ApiErrorView(error: error, onRetry: () => ref.invalidate(advertiserControllerProvider)),
      ),
      _ => PageScaffold(
        appBar: AppBar(title: FitText(l10n.advertiserProfileTitle)),
        body: const Loading(),
      ),
    };
  }
}

class _Overview extends ConsumerWidget {
  const _Overview({required this.profile});

  final AdvertiserProfile profile;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final cea = profile.ceaNumber;

    return PageScaffold(
      appBar: AppBar(title: FitText(l10n.advertiserProfileTitle)),
      body: RefreshIndicator(
        onRefresh: () => ref.read(advertiserControllerProvider.notifier).reload(),
        child: ListView(
          padding: const EdgeInsets.only(bottom: Space.xxl),
          children: [
            _Readiness(profile: profile),
            _Header(l10n.advertiserTypeTitle),
            ListTile(
              leading: const Icon(Icons.badge_outlined),
              title: Text(profile.type.label(l10n)),
              subtitle: cea == null ? null : Text(l10n.ceaNumberDeclared(cea)),
              trailing: TextButton(
                onPressed: () => context.push(AppRoutes.advertiserType),
                child: Text(l10n.changeButton),
              ),
            ),
            const Divider(),
            _Header(l10n.declarationsTitle),
            ListTile(
              leading: Icon(
                profile.declarations.upToDate ? Icons.check_circle_outline : Icons.assignment_outlined,
                color: theme.colorScheme.primary,
              ),
              title: Text(
                profile.declarations.upToDate
                    ? l10n.declarationsAccepted
                    : profile.declarations.needsReacceptance
                    ? l10n.declarationsUpdated
                    : l10n.declarationsNeeded,
              ),
              trailing: profile.declarations.upToDate
                  ? null
                  : FilledButton.tonal(
                      onPressed: () => context.push(AppRoutes.advertiserDeclarations),
                      child: Text(l10n.declarationsOpen),
                    ),
            ),
            const Divider(),
            _Header(l10n.contactsTitle),
            Padding(
              padding: const EdgeInsets.symmetric(horizontal: Space.l),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                spacing: Space.s,
                children: [
                  if (profile.contactVerified) const VerificationBadge(kind: VerificationKind.contact),
                  Text(
                    profile.contactVerified
                        ? l10n.contactVerifiedHint
                        : profile.contactChecksAvailable
                        ? l10n.contactUnverifiedHint
                        : profile.whatsAppChecksAvailable
                        ? l10n.contactWhatsAppHint
                        : l10n.contactChecksUnavailable,
                    style: theme.textTheme.bodySmall?.copyWith(color: theme.colorScheme.onSurfaceVariant),
                  ),
                  if (profile.emailVerified) const VerificationBadge(kind: VerificationKind.email),
                  Text(
                    l10n.contactsIntro,
                    style: theme.textTheme.bodyMedium?.copyWith(color: theme.colorScheme.onSurfaceVariant),
                  ),
                ],
              ),
            ),
            if (profile.contacts.isEmpty)
              ListTile(title: Text(l10n.contactsEmpty, style: theme.textTheme.bodyMedium))
            else
              for (final contact in profile.contacts) _ContactTile(contact: contact),
            Padding(
              padding: const EdgeInsets.symmetric(horizontal: Space.l, vertical: Space.s),
              child: Align(
                alignment: AlignmentDirectional.centerStart,
                child: OutlinedButton.icon(
                  onPressed: () => context.push(AppRoutes.advertiserAddContact),
                  icon: const Icon(Icons.add),
                  label: Text(l10n.contactAdd),
                ),
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _Readiness extends StatelessWidget {
  const _Readiness({required this.profile});

  final AdvertiserProfile profile;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final ready = profile.readyToPublish;
    final colors = context.appColors;
    final background = ready ? colors.successContainer : theme.colorScheme.secondaryContainer;
    final foreground = ready ? colors.onSuccessContainer : theme.colorScheme.onSecondaryContainer;

    return Container(
      margin: const EdgeInsets.all(Space.l),
      padding: const EdgeInsets.all(Space.l),
      decoration: BoxDecoration(color: background, borderRadius: BorderRadius.circular(Radii.m)),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Icon(ready ? Icons.check_circle_outline : Icons.info_outline, color: foreground),
          const SizedBox(width: Space.m),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              spacing: Space.xs,
              children: [
                Semantics(
                  header: true,
                  child: Text(
                    ready ? l10n.readyTitle : l10n.notReadyTitle,
                    style: theme.textTheme.titleMedium?.copyWith(color: foreground),
                  ),
                ),
                Text(
                  ready
                      ? l10n.readyMessage
                      : profile.declarations.upToDate
                      ? l10n.notReadyRestricted
                      : l10n.notReadyDeclarations,
                  style: theme.textTheme.bodyMedium?.copyWith(color: foreground),
                ),
              ],
            ),
          ),
        ],
      ),
    );
  }
}

enum _ContactAction { show, hide, remove }

class _ContactTile extends ConsumerWidget {
  const _ContactTile({required this.contact});

  final ContactChannel contact;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final controller = ref.read(advertiserControllerProvider.notifier);

    Future<void> run(Future<void> Function() action) async {
      try {
        await action();
      } on Exception catch (e) {
        if (context.mounted) {
          ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(advertiserErrorText(l10n, e))));
        }
      }
    }

    return ListTile(
      leading: Icon(contact.kind.icon),
      title: Text('${contact.kind.label(l10n)}  ${contact.value}'),
      subtitle: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        spacing: Space.xs,
        children: [
          if (contact.verified)
            VerificationBadge(
              kind: contact.kind == ContactKind.phone ? VerificationKind.phone : VerificationKind.contact,
            ),
          Text(
            contact.showOnListings ? l10n.contactShowOnListings : l10n.contactHidden,
            style: theme.textTheme.bodySmall,
          ),
        ],
      ),
      isThreeLine: contact.verified,
      trailing: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          if (!contact.verified && (contact.canVerify || contact.canVerifyByWhatsApp))
            TextButton(
              onPressed: () => context.push(AppRoutes.advertiserVerifyContact(contact.id)),
              child: Text(l10n.contactVerify),
            ),
          PopupMenuButton<_ContactAction>(
            onSelected: (action) => run(() async {
              switch (action) {
                case _ContactAction.show || _ContactAction.hide:
                  await controller.setShowOnListings(contact.id, show: action == _ContactAction.show);
                case _ContactAction.remove:
                  final confirmed = await showConfirmDialog(
                    context,
                    title: l10n.contactRemoveConfirmTitle,
                    message: l10n.contactRemoveConfirmMessage,
                    cancelLabel: l10n.dialogCancel,
                    confirmLabel: l10n.contactRemove,
                    destructive: true,
                  );
                  if (confirmed) {
                    await controller.removeContact(contact.id);
                  }
              }
            }),
            itemBuilder: (_) => [
              PopupMenuItem(
                value: contact.showOnListings ? _ContactAction.hide : _ContactAction.show,
                child: Text(contact.showOnListings ? l10n.contactHidden : l10n.contactShowOnListings),
              ),
              PopupMenuItem(value: _ContactAction.remove, child: Text(l10n.contactRemove)),
            ],
          ),
        ],
      ),
    );
  }
}

class _Header extends StatelessWidget {
  const _Header(this.text);

  final String text;

  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.fromLTRB(Space.l, Space.l, Space.l, Space.xs),
    child: Semantics(
      header: true,
      child: Text(
        text,
        style: Theme.of(context).textTheme.titleSmall?.copyWith(color: Theme.of(context).colorScheme.primary),
      ),
    ),
  );
}
