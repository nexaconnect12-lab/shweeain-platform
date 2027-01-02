import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/design/tokens.dart';
import '../../../core/widgets/fit_text.dart';
import '../../../core/widgets/page_scaffold.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../data/advertiser_models.dart';
import '../state/advertiser_state.dart';
import 'advertiser_labels.dart';

/// Choose who is advertising; agents also give their CEA number (INV-09). The format is checked here for a quick
/// answer and again by the server, which decides.
class AdvertiserTypePage extends ConsumerStatefulWidget {
  const AdvertiserTypePage({super.key, required this.initial});

  /// The current profile when changing it; null when setting up for the first time.
  final AdvertiserProfile? initial;

  /// Salesperson `R123456A` or agency licence `L1234567A`, spaces ignored (same rule as the server).
  static final ceaPattern = RegExp(r'^(R[0-9]{6}|L[0-9]{7})[A-Z]$');

  static String normalizeCea(String value) => value.replaceAll(RegExp(r'\s'), '').toUpperCase();

  @override
  ConsumerState<AdvertiserTypePage> createState() => _AdvertiserTypePageState();
}

class _AdvertiserTypePageState extends ConsumerState<AdvertiserTypePage> {
  late AdvertiserType? _type = widget.initial?.type;
  late final _cea = TextEditingController(text: widget.initial?.ceaNumber ?? '');
  String? _ceaError;
  String? _error;
  bool _saving = false;

  @override
  void dispose() {
    _cea.dispose();
    super.dispose();
  }

  Future<void> _save() async {
    final l10n = AppLocalizations.of(context);
    final type = _type;
    if (type == null) {
      return;
    }

    final cea = AdvertiserTypePage.normalizeCea(_cea.text);
    if (type == AdvertiserType.agent && !AdvertiserTypePage.ceaPattern.hasMatch(cea)) {
      setState(() => _ceaError = l10n.ceaNumberInvalid);
      return;
    }

    setState(() {
      _saving = true;
      _ceaError = null;
      _error = null;
    });
    try {
      await ref.read(advertiserControllerProvider.notifier).setUp(type, ceaNumber: cea);
      if (mounted && widget.initial != null && context.canPop()) {
        context.pop();
      }
    } on Exception catch (e) {
      if (mounted) {
        setState(() => _error = advertiserErrorText(l10n, e));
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

    return PageScaffold(
      appBar: AppBar(title: FitText(l10n.advertiserProfileTitle)),
      body: ListView(
        padding: const EdgeInsets.all(Space.l),
        children: [
          if (widget.initial == null)
            Padding(
              padding: const EdgeInsets.only(bottom: Space.l),
              child: Text(l10n.advertiserIntro, style: theme.textTheme.bodyLarge),
            ),
          Semantics(header: true, child: Text(l10n.advertiserTypeTitle, style: theme.textTheme.titleMedium)),
          const SizedBox(height: Space.s),
          RadioGroup<AdvertiserType>(
            groupValue: _type,
            onChanged: (type) => setState(() {
              _type = type;
              _ceaError = null;
            }),
            child: Column(
              children: [
                for (final type in AdvertiserType.values)
                  RadioListTile<AdvertiserType>(
                    value: type,
                    title: Text(type.label(l10n)),
                    subtitle: Text(type.hint(l10n)),
                    contentPadding: EdgeInsets.zero,
                  ),
              ],
            ),
          ),
          if (_type == AdvertiserType.agent) ...[
            const SizedBox(height: Space.m),
            TextField(
              controller: _cea,
              textCapitalization: TextCapitalization.characters,
              autocorrect: false,
              maxLength: 12,
              decoration: InputDecoration(
                label: FitText(l10n.ceaNumberLabel),
                helperText: l10n.ceaNumberHelp,
                helperMaxLines: 4,
                errorText: _ceaError,
                errorMaxLines: 3,
              ),
            ),
          ],
          if (_error case final error?) ...[
            const SizedBox(height: Space.m),
            Text(error, style: theme.textTheme.bodyMedium?.copyWith(color: theme.colorScheme.error)),
          ],
          const SizedBox(height: Space.xl),
          FilledButton(onPressed: _type == null || _saving ? null : _save, child: Text(l10n.saveButton)),
        ],
      ),
    );
  }
}

/// The type form for an existing profile (route `/account/advertiser/type`).
class ChangeAdvertiserTypePage extends ConsumerWidget {
  const ChangeAdvertiserTypePage({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) =>
      AdvertiserTypePage(initial: ref.watch(advertiserControllerProvider).value);
}
