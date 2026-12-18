import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/routing/app_routes.dart';
import '../../core/design/tokens.dart';
import '../../core/settings/app_settings.dart';
import '../../l10n/generated/app_localizations.dart';

/// Account tab: language and appearance now; sign-in and profile later.
class AccountPage extends ConsumerWidget {
  const AccountPage({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final settings = ref.watch(appSettingsProvider);
    final notifier = ref.read(appSettingsProvider.notifier);

    return Scaffold(
      appBar: AppBar(title: Text(l10n.accountTitle)),
      body: ListView(
        children: [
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
        ],
      ),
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
