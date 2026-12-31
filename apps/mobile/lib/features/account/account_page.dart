import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/app_info/app_update.dart';
import '../../core/app_info/app_version.dart';
import '../../core/auth/auth_controller.dart';
import '../../core/auth/authenticator.dart';
import '../../core/routing/app_routes.dart';
import '../../core/widgets/adaptive_dialog.dart';
import '../../core/design/tokens.dart';
import '../../core/settings/app_settings.dart';
import '../../core/share/share_links.dart';
import '../../core/share/web_page.dart';
import '../../core/widgets/fit_text.dart';
import '../../core/widgets/loading.dart';
import '../../core/widgets/page_scaffold.dart';
import '../../l10n/generated/app_localizations.dart';
import '../notifications/state/notification_state.dart';
import '../update/update_views.dart';

/// The Singapore Open Data Licence (docs/compliance/LOCATION_DATA_SOURCES.md).
const openDataLicence = 'https://data.gov.sg/open-data-licence';

/// Account tab: sign-in and the advertiser profile (Phase 12), language and appearance.
class AccountPage extends ConsumerWidget {
  const AccountPage({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final settings = ref.watch(appSettingsProvider);
    final notifier = ref.read(appSettingsProvider.notifier);
    final links = ref.watch(shareLinksProvider);
    final language = Localizations.localeOf(context).languageCode;
    final updateReady = ref.watch(appUpdateProvider.select((state) => state.update == AppUpdate.ready));
    final pages = [
      if (links.help(language) case final page?) (Icons.help_outline, l10n.helpTitle, page),
      if (links.privacy(language) case final page?) (Icons.privacy_tip_outlined, l10n.privacyNoticeTitle, page),
      if (links.terms(language) case final page?) (Icons.gavel_outlined, l10n.termsTitle, page),
    ];

    return PageScaffold(
      appBar: AppBar(title: FitText(l10n.accountTitle)),
      body: ListView(
        children: [
          const _AccountSection(),
          const Divider(),
          _SectionTitle(l10n.languageTitle),
          _Choice(label: l10n.languageSystem, selected: settings.locale == null, onTap: () => notifier.setLocale(null)),
          _Choice(
            label: l10n.languageEnglish,
            selected: settings.locale?.languageCode == 'en',
            onTap: () => notifier.setLocale(const Locale('en')),
          ),
          _Choice(
            label: l10n.languageMyanmar,
            selected: settings.locale?.languageCode == 'my',
            onTap: () => notifier.setLocale(const Locale('my')),
          ),
          const Divider(),
          _SectionTitle(l10n.appearanceTitle),
          for (final (mode, label) in [
            (ThemeMode.system, l10n.appearanceSystem),
            (ThemeMode.light, l10n.appearanceLight),
            (ThemeMode.dark, l10n.appearanceDark),
          ])
            _Choice(label: label, selected: settings.themeMode == mode, onTap: () => notifier.setThemeMode(mode)),
          if (AppRoutes.galleryAvailable) ...[
            const Divider(),
            ListTile(
              leading: const Icon(Icons.palette_outlined),
              title: Text(l10n.galleryTitle),
              subtitle: Text(l10n.galleryOpen),
              trailing: const Icon(Icons.chevron_right),
              onTap: () => context.go(AppRoutes.gallery),
            ),
          ],
          if (pages.isNotEmpty) const Divider(),
          for (final (icon, title, page) in pages)
            ListTile(
              leading: Icon(icon),
              title: Text(title),
              subtitle: Text(l10n.privacyNoticeSubtitle),
              trailing: const Icon(Icons.open_in_new),
              onTap: () => openPageOrShowAddress(context, ref, page),
            ),
          const Divider(),
          _SectionTitle(l10n.dataSourcesTitle),
          Padding(
            padding: const EdgeInsets.fromLTRB(Space.l, Space.xs, Space.l, Space.l),
            // The licence asks for this notice with a link; the address can be selected and copied.
            child: SelectableText(
              '${l10n.dataSourcesNotice}\n$openDataLicence',
              style: Theme.of(context).textTheme.bodySmall,
            ),
          ),
          if (ref.watch(appVersionProvider).value case final version?) ...[
            const Divider(),
            ListTile(
              leading: const Icon(Icons.info_outline),
              title: Text(l10n.appVersionTitle),
              subtitle: Text(updateReady ? '$version\n${l10n.updateReadyTitle}' : version),
              trailing: updateReady ? const Icon(Icons.open_in_new) : null,
              onTap: updateReady ? () => openStoreOrSayHow(context, ref) : null,
            ),
          ],
        ],
      ),
    );
  }
}

/// Signed out: why and how to sign in. Signed in: the advertiser profile and signing out.
class _AccountSection extends ConsumerWidget {
  const _AccountSection();

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final auth = ref.watch(authControllerProvider);
    final controller = ref.read(authControllerProvider.notifier);

    if (auth.status == AuthStatus.restoring) {
      return const Padding(padding: EdgeInsets.all(Space.l), child: Loading());
    }

    if (!auth.signedIn) {
      final note = switch (auth.failure) {
        AuthFailure.notConfigured => l10n.signInNotConfigured,
        AuthFailure.unavailable => l10n.signInUnavailable,
        AuthFailure.sessionEnded => l10n.sessionEnded,
        null => null,
      };
      return Padding(
        padding: const EdgeInsets.all(Space.l),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          spacing: Space.s,
          children: [
            Semantics(header: true, child: Text(l10n.accountSignInTitle, style: theme.textTheme.titleMedium)),
            Text(l10n.accountSignInMessage, style: theme.textTheme.bodyMedium),
            if (note != null)
              Text(
                note,
                style: theme.textTheme.bodyMedium?.copyWith(
                  color: auth.failure == AuthFailure.notConfigured
                      ? theme.colorScheme.onSurfaceVariant
                      : theme.colorScheme.error,
                ),
              ),
            const SizedBox(height: Space.xs),
            FilledButton(
              onPressed: auth.busy || auth.failure == AuthFailure.notConfigured ? null : controller.signIn,
              child: Text(l10n.signInButton),
            ),
          ],
        ),
      );
    }

    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        _SectionTitle(l10n.accountSectionAccount),
        ListTile(
          leading: const Icon(Icons.account_circle_outlined),
          title: Text(l10n.signedInTitle),
          subtitle: auth.email == null ? null : Text(auth.email!),
        ),
        ListTile(
          leading: const Icon(Icons.list_alt_outlined),
          title: Text(l10n.myAdsTitle),
          trailing: const Icon(Icons.chevron_right),
          onTap: () => context.go(AppRoutes.myAds),
        ),
        ListTile(
          leading: const Icon(Icons.person_search_outlined),
          title: Text(l10n.myWantedTitle),
          trailing: const Icon(Icons.chevron_right),
          onTap: () => context.go(AppRoutes.myWanted),
        ),
        ListTile(
          leading: const Icon(Icons.storefront_outlined),
          title: Text(l10n.advertiserProfileTitle),
          subtitle: Text(l10n.advertiserProfileSubtitle),
          trailing: const Icon(Icons.chevron_right),
          onTap: () => context.go(AppRoutes.advertiser),
        ),
        ListTile(
          leading: const Icon(Icons.notifications_none),
          title: Text(l10n.notificationSettingsTitle),
          subtitle: Text(l10n.notificationSettingsSubtitle),
          trailing: const Icon(Icons.chevron_right),
          onTap: () => context.go(AppRoutes.notificationSettings),
        ),
        ListTile(
          leading: const Icon(Icons.block),
          title: Text(l10n.blockedTitle),
          subtitle: Text(l10n.blockedSubtitle),
          trailing: const Icon(Icons.chevron_right),
          onTap: () => context.go(AppRoutes.blockedPeople),
        ),
        ListTile(
          leading: const Icon(Icons.shield_outlined),
          title: Text(l10n.accountDataTitle),
          subtitle: Text(l10n.accountDataSubtitle),
          trailing: const Icon(Icons.chevron_right),
          onTap: () => context.go(AppRoutes.accountData),
        ),
        ListTile(
          leading: const Icon(Icons.logout),
          title: Text(l10n.signOutButton),
          enabled: !auth.busy,
          onTap: () async {
            final confirmed = await showConfirmDialog(
              context,
              title: l10n.signOutConfirmTitle,
              message: l10n.signOutConfirmMessage,
              cancelLabel: l10n.dialogCancel,
              confirmLabel: l10n.signOutButton,
            );
            if (confirmed) {
              await ref.read(deviceRegistrationProvider.notifier).unregister();
              await controller.signOut();
            }
          },
        ),
      ],
    );
  }
}

class _SectionTitle extends StatelessWidget {
  const _SectionTitle(this.text);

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

/// One option of a single choice; the selected one carries a check mark.
class _Choice extends StatelessWidget {
  const _Choice({required this.label, required this.selected, required this.onTap});

  final String label;
  final bool selected;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) => Semantics(
    inMutuallyExclusiveGroup: true,
    checked: selected,
    child: ListTile(
      title: Text(label),
      selected: selected,
      trailing: selected ? const Icon(Icons.check) : null,
      onTap: onTap,
    ),
  );
}
