import 'package:material_ui/material_ui.dart';

import '../../core/widgets/empty_state.dart';
import '../../core/widgets/fit_text.dart';
import '../../core/widgets/page_scaffold.dart';
import '../../l10n/generated/app_localizations.dart';

/// An honest placeholder for a tab whose screens come in a later phase.
class ComingSoonPage extends StatelessWidget {
  const ComingSoonPage({super.key, required this.title, required this.icon});

  final String Function(AppLocalizations l10n) title;
  final IconData icon;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);

    return PageScaffold(
      appBar: AppBar(title: FitText(title(l10n))),
      body: EmptyState(icon: icon, title: l10n.comingSoonTitle, message: l10n.comingSoonMessage),
    );
  }
}
