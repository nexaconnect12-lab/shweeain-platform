import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../core/app_info/app_update.dart';
import '../core/app_info/error_reporter.dart';
import '../core/design/theme.dart';
import '../core/settings/app_settings.dart';
import '../features/account/data/account_data.dart';
import '../features/update/update_views.dart';
import '../l10n/generated/app_localizations.dart';
import 'link_opener.dart';
import 'push_opener.dart';
import 'router.dart';
import 'terms_opener.dart';

class ShweEainApp extends ConsumerWidget {
  const ShweEainApp({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final settings = ref.watch(appSettingsProvider);
    ref.watch(exportCleanupProvider);
    ref.watch(pushOpenerProvider);
    ref.watch(linkOpenerProvider);
    ref.watch(termsOpenerProvider);
    final router = ref.watch(routerProvider);
    ref.watch(errorReporterProvider)?.page = () => router.state.fullPath;
    final tooOld = ref.watch(appUpdateProvider.select((state) => state.update == AppUpdate.needed));

    return MaterialApp.router(
      onGenerateTitle: (context) => AppLocalizations.of(context).appTitle,
      debugShowCheckedModeBanner: false,
      theme: AppTheme.light(),
      darkTheme: AppTheme.dark(),
      themeMode: settings.themeMode,
      locale: settings.locale,
      supportedLocales: AppLocalizations.supportedLocales,
      localizationsDelegates: AppLocalizations.localizationsDelegates,
      routerConfig: router,
      // Line heights follow the language actually shown (phone or chosen).
      builder: (context, child) => Theme(
        data: AppTheme.forLocale(Theme.of(context), Localizations.localeOf(context)),
        child: tooOld ? const UpdateNeededPage() : child!,
      ),
    );
  }
}
