import 'package:flutter/foundation.dart' show TargetPlatform, defaultTargetPlatform;
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/app_info/app_update.dart';
import '../../core/design/tokens.dart';
import '../../core/widgets/empty_state.dart';
import '../../l10n/generated/app_localizations.dart';

/// The texts name the store of this phone.
bool get _isApple => defaultTargetPlatform == TargetPlatform.iOS;

Future<void> openStoreOrSayHow(BuildContext context, WidgetRef ref) async {
  final messenger = ScaffoldMessenger.of(context);
  final l10n = AppLocalizations.of(context);
  final how = _isApple ? l10n.updateStoreClosedApple : l10n.updateStoreClosed;
  if (!await ref.read(openAppStoreProvider)()) {
    messenger.showSnackBar(SnackBar(content: Text(how)));
  }
}

/// A newer version is in the store. On the home page only, and never again for this version after "Not now".
class UpdateNotice extends ConsumerWidget {
  const UpdateNotice({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    if (!ref.watch(appUpdateProvider.select((state) => state.showNotice))) {
      return const SizedBox.shrink();
    }

    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    return Card(
      margin: const EdgeInsets.fromLTRB(Space.l, Space.l, Space.l, 0),
      child: Padding(
        padding: const EdgeInsets.all(Space.l),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              spacing: Space.m,
              children: [
                Icon(Icons.system_update_outlined, color: theme.colorScheme.primary),
                Expanded(child: Text(l10n.updateReadyTitle, style: theme.textTheme.titleMedium)),
              ],
            ),
            const SizedBox(height: Space.s),
            Text(l10n.updateReadyMessage),
            const SizedBox(height: Space.m),
            Wrap(
              spacing: Space.s,
              runSpacing: Space.s,
              children: [
                FilledButton(onPressed: () => openStoreOrSayHow(context, ref), child: Text(l10n.updateAction)),
                TextButton(
                  onPressed: () => ref.read(appUpdateProvider.notifier).putAway(),
                  child: Text(l10n.updateNotNow),
                ),
              ],
            ),
          ],
        ),
      ),
    );
  }
}

/// All that a version too old to be used still shows. It stands in place of every page, so nothing leads around it.
class UpdateNeededPage extends ConsumerWidget {
  const UpdateNeededPage({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    return Scaffold(
      body: SafeArea(
        child: EmptyState(
          icon: Icons.system_update_outlined,
          title: l10n.updateNeededTitle,
          message: _isApple ? l10n.updateNeededMessageApple : l10n.updateNeededMessage,
          action: FilledButton(onPressed: () => openStoreOrSayHow(context, ref), child: Text(l10n.updateAction)),
        ),
      ),
    );
  }
}
