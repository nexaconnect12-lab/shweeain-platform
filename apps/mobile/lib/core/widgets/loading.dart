import 'package:material_ui/material_ui.dart';

import '../../l10n/generated/app_localizations.dart';

/// Shown while a page or a list loads. Screen readers say so: without it the page would seem empty to them.
class Loading extends StatelessWidget {
  const Loading({super.key});

  @override
  Widget build(BuildContext context) => Center(
    child: Semantics(
      container: true,
      liveRegion: true,
      label: AppLocalizations.of(context).loading,
      child: const ExcludeSemantics(child: CircularProgressIndicator()),
    ),
  );
}
