import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api/api_client.dart';
import '../../../core/design/tokens.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../data/ai_help.dart';
import '../data/missing_answers.dart';
import '../data/post_models.dart';
import '../state/ai_help_state.dart';
import '../state/post_state.dart';
import 'post_labels.dart';

/// AI help with the text (FR-AI-01, FR-AI-02, ADR-0027). Shown only while the server offers it. Says before anything
/// is sent where it goes; the answer is a proposal the advertiser takes over or not.
class AiHelpCard extends ConsumerWidget {
  const AiHelpCard({super.key, required this.adId, required this.data, required this.editor});

  final String adId;
  final DraftData data;
  final DraftEditor editor;

  static String _error(AppLocalizations l10n, Object error) => switch (error) {
    ApiException(code: 'ai.daily_limit') => l10n.aiErrorDailyLimit,
    ApiException(code: 'ai.budget_used' || 'ai.unavailable') => l10n.aiErrorUnavailable,
    ApiException(code: 'ai.not_enough_answers') => l10n.aiErrorNotEnoughAnswers,
    ApiException(code: 'ai.contact_details') => l10n.aiErrorPersonalDetails,
    ApiException(failure: ApiFailure.offline) => l10n.errorOfflineMessage,
    _ => l10n.aiErrorNoText,
  };

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final status = ref.watch(aiHelpStatusProvider).value;
    final help = ref.watch(aiHelpProvider(adId));
    final offered = status != null && status.available;
    if (!offered && help is AiHelpIdle) {
      return const SizedBox.shrink();
    }

    final notifier = ref.read(aiHelpProvider(adId).notifier);
    bool has(String part) => data.text('text.title$part') != null || data.text('text.description$part') != null;
    final canAsk = offered && status.remainingToday > 0 && help is! AiHelpWorking;
    Widget button(AiHelpTask task, IconData icon, String label) => OutlinedButton.icon(
      onPressed: canAsk ? () => notifier.ask(task, data) : null,
      icon: Icon(icon),
      label: Text(label),
    );
    final small = theme.textTheme.bodySmall?.copyWith(color: theme.colorScheme.onSurfaceVariant);

    return Padding(
      padding: const EdgeInsets.only(bottom: Space.xl),
      child: Card.outlined(
        margin: EdgeInsets.zero,
        child: Padding(
          padding: const EdgeInsets.all(Space.l),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            spacing: Space.s,
            children: [
              Semantics(header: true, child: Text(l10n.aiTitle, style: theme.textTheme.titleSmall)),
              Text(l10n.aiNotice, style: small),
              if (help case AiHelpProposed(:final proposal))
                _Proposal(
                  proposal: proposal,
                  onUse: () {
                    editor.edit(proposal.applyTo);
                    notifier.clear();
                  },
                  onKeep: notifier.clear,
                )
              else ...[
                Wrap(
                  spacing: Space.s,
                  runSpacing: Space.s,
                  children: [
                    button(AiHelpTask.write, Icons.edit_note, l10n.aiWrite),
                    if (has('En')) button(AiHelpTask.toMyanmar, Icons.translate, l10n.aiToMyanmar),
                    if (has('My')) button(AiHelpTask.toEnglish, Icons.translate, l10n.aiToEnglish),
                    if (has('En') || has('My')) button(AiHelpTask.improve, Icons.spellcheck, l10n.aiImprove),
                  ],
                ),
                if (help is AiHelpWorking)
                  Semantics(
                    liveRegion: true,
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      spacing: Space.s,
                      children: [
                        Text(l10n.aiWorking),
                        const ExcludeSemantics(child: LinearProgressIndicator()),
                      ],
                    ),
                  ),
                if (help case AiHelpFailed(:final error))
                  Semantics(
                    liveRegion: true,
                    child: Text(_error(l10n, error), style: TextStyle(color: theme.colorScheme.error)),
                  ),
                if (offered) Text(l10n.aiRemaining(status.remainingToday), style: small),
              ],
            ],
          ),
        ),
      ),
    );
  }
}

class _Proposal extends StatelessWidget {
  const _Proposal({required this.proposal, required this.onUse, required this.onKeep});

  final AiProposal proposal;
  final VoidCallback onUse;
  final VoidCallback onKeep;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      spacing: Space.m,
      children: [
        Semantics(liveRegion: true, child: Text(l10n.aiCheck, style: theme.textTheme.bodyMedium)),
        for (final (label, text) in [
          (l10n.titleMyLabel, proposal.titleMy),
          (l10n.descriptionMyLabel, proposal.descriptionMy),
          (l10n.titleEnLabel, proposal.titleEn),
          (l10n.descriptionEnLabel, proposal.descriptionEn),
        ])
          if (text != null)
            Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              spacing: Space.xs,
              children: [
                Text(label, style: theme.textTheme.labelLarge),
                Text(text),
              ],
            ),
        Wrap(
          spacing: Space.s,
          runSpacing: Space.s,
          children: [
            FilledButton(onPressed: onUse, child: Text(l10n.aiUse)),
            TextButton(onPressed: onKeep, child: Text(l10n.aiKeep)),
          ],
        ),
      ],
    );
  }
}

/// Optional questions the ad leaves open, by step; a tap goes there.
class MissingAnswersCard extends StatelessWidget {
  const MissingAnswersCard({super.key, required this.data, required this.steps, required this.onGo});

  final DraftData data;

  /// The steps that can be changed (fewer for a published ad).
  final List<WizardStep> steps;
  final void Function(WizardStep step) onGo;

  static String _label(AppLocalizations l10n, String path) => switch (path.split('.').last) {
    'ownerStaying' => l10n.ownerStayingLabel,
    'bathroomType' => l10n.bathroomLabel,
    'bedType' => l10n.bedLabel,
    'furnishing' => l10n.furnishingLabel,
    'availableFrom' => l10n.availableFromLabel,
    'cooking' => l10n.cookingLabel,
    'visitors' => l10n.visitorsLabel,
    'minLeaseMonths' => l10n.leaseLabel,
    'amenityIds' => l10n.wizardStepAmenities,
    'photoIds' => l10n.wizardStepPhotos,
    _ when path.startsWith('offer.deposit') => l10n.depositLabel,
    _ when path.startsWith('offer.agentFee') => l10n.agentFeeLabel,
    _ => l10n.utilitiesLabel,
  };

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final open = <WizardStep, List<String>>{};
    for (final path in MissingAnswers.of(data)) {
      final step = WizardStepLabels.forField(path);
      if (steps.contains(step)) {
        (open[step] ??= []).add(_label(l10n, path));
      }
    }

    if (open.isEmpty) {
      return const SizedBox.shrink();
    }

    return Padding(
      padding: const EdgeInsets.only(bottom: Space.xl),
      child: Card.outlined(
        margin: EdgeInsets.zero,
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Padding(
              padding: const EdgeInsets.fromLTRB(Space.l, Space.l, Space.l, Space.s),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                spacing: Space.s,
                children: [
                  Semantics(header: true, child: Text(l10n.missingTitle, style: theme.textTheme.titleSmall)),
                  Text(
                    l10n.missingMessage,
                    style: theme.textTheme.bodySmall?.copyWith(color: theme.colorScheme.onSurfaceVariant),
                  ),
                ],
              ),
            ),
            for (final MapEntry(key: step, value: labels) in open.entries)
              ListTile(
                title: Text(step.title(l10n)),
                subtitle: labels.length == 1 && labels.single == step.title(l10n)
                    ? null
                    : Text(labels.join(l10n.localeName == 'my' ? '၊ ' : ', ')),
                trailing: const Icon(Icons.chevron_right),
                onTap: () => onGo(step),
              ),
          ],
        ),
      ),
    );
  }
}
