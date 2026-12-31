import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/routing/app_routes.dart';
import '../../core/widgets/empty_state.dart';
import '../../core/widgets/fit_text.dart';
import '../../core/widgets/page_scaffold.dart';
import '../../l10n/generated/app_localizations.dart';

/// Shown for a location the app does not know. It never shows the link,
/// which may carry codes or personal data.
class NotFoundPage extends StatelessWidget {
  const NotFoundPage({super.key});

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);

    return PageScaffold(
      appBar: AppBar(title: FitText(l10n.notFoundTitle)),
      body: EmptyState(
        icon: Icons.link_off,
        title: l10n.notFoundTitle,
        message: l10n.notFoundMessage,
        action: FilledButton(onPressed: () => context.go(AppRoutes.search), child: Text(l10n.notFoundAction)),
      ),
    );
  }
}
