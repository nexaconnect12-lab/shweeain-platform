import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api/api_error_view.dart';
import '../../../core/design/tokens.dart';
import '../../../core/widgets/fit_text.dart';
import '../../../core/widgets/loading.dart';
import '../../../core/widgets/page_scaffold.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../state/advertiser_state.dart';
import 'advertiser_labels.dart';

/// The declarations in force, in the app's language, accepted as one version (the server records which).
class DeclarationsPage extends ConsumerStatefulWidget {
  const DeclarationsPage({super.key});

  @override
  ConsumerState<DeclarationsPage> createState() => _DeclarationsPageState();
}

class _DeclarationsPageState extends ConsumerState<DeclarationsPage> {
  bool _agreed = false;
  bool _saving = false;
  String? _error;

  Future<void> _accept(int version) async {
    final l10n = AppLocalizations.of(context);
    setState(() {
      _saving = true;
      _error = null;
    });
    try {
      await ref.read(advertiserControllerProvider.notifier).acceptDeclarations(version);
      if (mounted) {
        context.pop();
      }
    } on Exception catch (e) {
      if (mounted) {
        // A newer version came into force meanwhile: show it and ask again.
        ref.invalidate(currentDeclarationsProvider);
        setState(() {
          _error = advertiserErrorText(l10n, e);
          _agreed = false;
        });
      }
    } finally {
      if (mounted) {
        setState(() => _saving = false);
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final language = Localizations.localeOf(context).languageCode;
    final declarations = ref.watch(currentDeclarationsProvider);

    return PageScaffold(
      appBar: AppBar(title: FitText(l10n.declarationsTitle)),
      body: switch (declarations) {
        AsyncData(:final value) => ListView(
          padding: const EdgeInsets.all(Space.l),
          children: [
            Text(l10n.declarationsIntro, style: theme.textTheme.bodyMedium),
            const SizedBox(height: Space.l),
            for (final item in value.items)
              Padding(
                padding: const EdgeInsets.only(bottom: Space.m),
                child: Row(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Icon(Icons.check, size: Sizes.iconM, color: theme.colorScheme.primary),
                    const SizedBox(width: Space.m),
                    Expanded(child: Text(item.text(language), style: theme.textTheme.bodyLarge)),
                  ],
                ),
              ),
            const SizedBox(height: Space.s),
            CheckboxListTile(
              value: _agreed,
              onChanged: _saving ? null : (v) => setState(() => _agreed = v ?? false),
              title: Text(l10n.declarationsAgree),
              controlAffinity: ListTileControlAffinity.leading,
              contentPadding: EdgeInsets.zero,
            ),
            if (_error case final error?)
              Padding(
                padding: const EdgeInsets.only(top: Space.s),
                child: Text(error, style: theme.textTheme.bodyMedium?.copyWith(color: theme.colorScheme.error)),
              ),
            const SizedBox(height: Space.l),
            FilledButton(
              onPressed: _agreed && !_saving ? () => _accept(value.version) : null,
              child: Text(l10n.declarationsAccept),
            ),
          ],
        ),
        AsyncError(:final error) => ApiErrorView(
          error: error,
          onRetry: () => ref.invalidate(currentDeclarationsProvider),
        ),
        _ => const Loading(),
      },
    );
  }
}
