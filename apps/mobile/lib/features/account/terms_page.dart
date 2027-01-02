import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/api/api_client.dart';
import '../../core/api/api_error_view.dart';
import '../../core/api/terms_gate.dart';
import '../../core/design/tokens.dart';
import '../../core/routing/app_routes.dart';
import '../../core/share/share_links.dart';
import '../../core/share/web_page.dart';
import '../../core/widgets/fit_text.dart';
import '../../core/widgets/loading.dart';
import '../../core/widgets/page_scaffold.dart';
import '../../l10n/generated/app_localizations.dart';

/// The version of the terms of use in force (0: none) and the one this member accepted.
typedef TermsState = ({int required, int? accepted});

final termsStateProvider = FutureProvider.autoDispose<TermsState>((ref) async {
  final json = await ref.watch(apiClientProvider).getJson('/profile/v1/me/terms', authenticated: true);
  return switch (json) {
    {'requiredVersion': final int required} => (required: required, accepted: json['acceptedVersion'] as int?),
    _ => throw const ApiException(ApiFailure.server),
  };
}, retry: (_, _) => null);

/// The main rules in short, the full terms on the website, and the member's agreement (ADR-0031).
class TermsPage extends ConsumerStatefulWidget {
  const TermsPage({super.key});

  @override
  ConsumerState<TermsPage> createState() => _TermsPageState();
}

class _TermsPageState extends ConsumerState<TermsPage> {
  late final TermsGate _gate;
  bool _agreed = false;
  bool _saving = false;
  bool _failed = false;

  @override
  void initState() {
    super.initState();
    _gate = ref.read(termsGateProvider);
  }

  @override
  void dispose() {
    // Closed in any other way than by accepting: the waiting call must not wait for ever.
    _gate.answer(accepted: false);
    super.dispose();
  }

  Future<void> _accept(int version) async {
    setState(() {
      _saving = true;
      _failed = false;
    });
    try {
      await ref.read(apiClientProvider).postJson('/profile/v1/me/terms', {'version': version}, authenticated: true);
      _done();
    } on Exception {
      if (mounted) {
        // Newer terms may have come into force meanwhile: load them and ask again.
        ref.invalidate(termsStateProvider);
        setState(() {
          _saving = false;
          _failed = true;
          _agreed = false;
        });
      }
    }
  }

  void _done() {
    _gate.answer(accepted: true);
    if (mounted) {
      _close();
    }
  }

  void _close() => context.canPop() ? context.pop() : context.go(AppRoutes.account);

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final terms = ref.watch(termsStateProvider);
    final page = ref.watch(shareLinksProvider).terms(Localizations.localeOf(context).languageCode);

    return PageScaffold(
      appBar: AppBar(title: FitText(l10n.termsTitle)),
      body: switch (terms) {
        AsyncData(:final value) => ListView(
          padding: const EdgeInsets.all(Space.l),
          children: [
            Text(l10n.termsIntro, style: theme.textTheme.bodyLarge),
            const SizedBox(height: Space.l),
            for (final (icon, point) in [
              (Icons.home_outlined, l10n.termsPointTrue),
              (Icons.block, l10n.termsPointBanned),
              (Icons.privacy_tip_outlined, l10n.termsPointPeople),
              (Icons.flag_outlined, l10n.termsPointAction),
              (Icons.visibility_outlined, l10n.termsPointSafe),
            ])
              Padding(
                padding: const EdgeInsets.only(bottom: Space.m),
                child: Row(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Icon(icon, size: Sizes.iconM, color: theme.colorScheme.primary),
                    const SizedBox(width: Space.m),
                    Expanded(child: Text(point, style: theme.textTheme.bodyMedium)),
                  ],
                ),
              ),
            if (page != null)
              Align(
                alignment: AlignmentDirectional.centerStart,
                child: TextButton.icon(
                  onPressed: () => openPageOrShowAddress(context, ref, page),
                  icon: const Icon(Icons.open_in_new),
                  label: Text(l10n.termsReadAll),
                ),
              ),
            if (value.required == 0 || value.accepted == value.required) ...[
              const SizedBox(height: Space.l),
              Text(l10n.termsAccepted, style: theme.textTheme.titleSmall),
              const SizedBox(height: Space.l),
              FilledButton(onPressed: _done, child: Text(l10n.termsContinue)),
            ] else ...[
              CheckboxListTile(
                value: _agreed,
                onChanged: _saving ? null : (v) => setState(() => _agreed = v ?? false),
                title: Text(l10n.termsAgree),
                controlAffinity: ListTileControlAffinity.leading,
                contentPadding: EdgeInsets.zero,
              ),
              if (_failed)
                Padding(
                  padding: const EdgeInsets.only(top: Space.s),
                  child: Text(
                    l10n.actionFailed,
                    style: theme.textTheme.bodyMedium?.copyWith(color: theme.colorScheme.error),
                  ),
                ),
              const SizedBox(height: Space.l),
              FilledButton(
                onPressed: _agreed && !_saving ? () => _accept(value.required) : null,
                child: Text(l10n.termsAccept),
              ),
              const SizedBox(height: Space.s),
              TextButton(onPressed: _saving ? null : _close, child: Text(l10n.termsNotNow)),
            ],
          ],
        ),
        AsyncError(:final error) => ApiErrorView(error: error, onRetry: () => ref.invalidate(termsStateProvider)),
        _ => const Loading(),
      },
    );
  }
}
