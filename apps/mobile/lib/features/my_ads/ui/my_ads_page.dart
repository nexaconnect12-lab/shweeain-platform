import 'dart:async';

import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api/api_error_view.dart';
import '../../../core/design/tokens.dart';
import '../../../core/format/formatters.dart';
import '../../../core/routing/app_routes.dart';
import '../../../core/share/sharer.dart';
import '../../../core/widgets/adaptive_dialog.dart';
import '../../../core/widgets/empty_state.dart';
import '../../../core/widgets/fit_text.dart';
import '../../../core/widgets/loading.dart';
import '../../../core/widgets/page_scaffold.dart';
import '../../../core/widgets/reload_when_shown.dart';
import '../../../core/widgets/price_label.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../appeals/data/appeal_repository.dart';
import '../../appeals/ui/appeal_section.dart';
import '../../post/ui/post_labels.dart';
import '../../post/ui/wizard_widgets.dart';
import '../data/my_ads_models.dart';
import '../data/my_ads_repository.dart';
import '../state/my_ads_state.dart';
import 'my_ads_labels.dart';

/// My ads (FR-LST-08): every published listing with its state, expiry, views and what can be done next. Reposting an
/// expired ad takes two taps from this list: Repost, then Repost now (OBJ-3).
class MyAdsPage extends ConsumerWidget {
  const MyAdsPage({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final ads = ref.watch(myAdsProvider).keepingData;
    Widget scaffold(Widget body) => PageScaffold(
      appBar: AppBar(title: FitText(l10n.myAdsTitle)),
      body: body,
    );

    return switch (ads) {
      AsyncData(:final value) when value.isEmpty => scaffold(
        EmptyState(icon: Icons.list_alt_outlined, title: l10n.myAdsEmptyTitle, message: l10n.myAdsEmptyMessage),
      ),
      AsyncData(:final value) => scaffold(
        RefreshIndicator(
          onRefresh: () => tellWhenReloadFails(context, ref.refresh(myAdsProvider.future)),
          child: ListView.separated(
            padding: const EdgeInsets.symmetric(vertical: Space.s),
            itemCount: value.length,
            separatorBuilder: (_, _) => const Divider(height: 1),
            itemBuilder: (_, i) => _MyAdTile(ad: value[i]),
          ),
        ),
      ),
      AsyncError(:final error) => scaffold(ApiErrorView(error: error, onRetry: () => ref.invalidate(myAdsProvider))),
      _ => scaffold(const Loading()),
    };
  }
}

class _MyAdTile extends ConsumerWidget {
  const _MyAdTile({required this.ad});

  final MyListing ad;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final expiry = _expiryLine(l10n, ad);

    return Semantics(
      button: true,
      child: InkWell(
        onTap: () => context.push(AppRoutes.myAd(ad.id)),
        child: Padding(
          padding: const EdgeInsets.symmetric(horizontal: Space.l, vertical: Space.m),
          child: Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            spacing: Space.m,
            children: [
              SizedBox.square(dimension: 64, child: PhotoThumbnail(id: ad.coverPhotoId)),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  spacing: Space.xs,
                  children: [
                    Text(
                      ad.title(l10n.localeName) ?? l10n.draftUntitled,
                      style: theme.textTheme.titleSmall,
                      maxLines: 2,
                      overflow: TextOverflow.ellipsis,
                    ),
                    _StateChip(state: ad.state),
                    if (ad.asked)
                      Text(
                        l10n.adAskTitle,
                        style: theme.textTheme.bodyMedium?.copyWith(color: theme.colorScheme.error),
                      ),
                    Text(_price(l10n, ad), style: theme.textTheme.bodyMedium),
                    if (expiry != null)
                      Text(
                        expiry,
                        style: theme.textTheme.bodySmall?.copyWith(
                          color: ad.expiresSoon || ad.state == 'expired' ? theme.colorScheme.error : null,
                        ),
                      ),
                    if (ad.live) Text(l10n.adViews(ad.views30Days), style: theme.textTheme.bodySmall),
                    if (ad.number case final number?) Text(l10n.adNumber('$number'), style: theme.textTheme.bodySmall),
                    if (ad.can('repost') && _repostOpen(ad))
                      Align(
                        alignment: AlignmentDirectional.centerStart,
                        child: FilledButton.tonalIcon(
                          onPressed: () => repostAd(context, ref, ad),
                          icon: const Icon(Icons.refresh),
                          label: Text(l10n.adActionRepost),
                        ),
                      ),
                  ],
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

/// The ad's state, as text (never colour alone).
class _StateChip extends StatelessWidget {
  const _StateChip({required this.state});

  final String state;

  @override
  Widget build(BuildContext context) {
    final scheme = Theme.of(context).colorScheme;
    final (background, foreground) = switch (state) {
      'active' => (scheme.primaryContainer, scheme.onPrimaryContainer),
      'rejected' || 'removed' || 'expired' => (scheme.errorContainer, scheme.onErrorContainer),
      _ => (scheme.surfaceContainerHighest, scheme.onSurfaceVariant),
    };

    return DecoratedBox(
      decoration: BoxDecoration(color: background, borderRadius: BorderRadius.circular(Radii.pill)),
      child: Padding(
        padding: const EdgeInsets.symmetric(horizontal: Space.s, vertical: 2),
        child: Text(
          MyAdsLabels.state(AppLocalizations.of(context), state),
          style: Theme.of(context).textTheme.labelMedium?.copyWith(color: foreground),
        ),
      ),
    );
  }
}

String _price(AppLocalizations l10n, MyListing ad) {
  final basis = PriceBasis.fromApi(ad.priceBasis)?.label(l10n) ?? ad.priceBasis;
  return '${Formatters.money(ad.priceAmount, currency: ad.currency)} · $basis';
}

String _date(AppLocalizations l10n, DateTime time) => Formatters.date(time.toLocal(), l10n.localeName);

String? _expiryLine(AppLocalizations l10n, MyListing ad) {
  final expires = ad.expiresAt;
  if (ad.state == 'expired') {
    return l10n.adExpiredMessage;
  }

  if (expires == null || ad.state != 'active') {
    return null;
  }

  return ad.expiresSoon ? l10n.adExpiresSoon(_date(l10n, expires)) : l10n.adExpiresOn(_date(l10n, expires));
}

/// Whether the cooldown has passed (the server checks again).
bool _repostOpen(MyListing ad) {
  final at = ad.repostAvailableAt;
  return at != null && !at.isAfter(DateTime.now());
}

/// Asks the advertiser to confirm the rent and move-in date, then reposts (FR-LST-09). Returns whether it worked.
Future<bool> repostAd(BuildContext context, WidgetRef ref, MyListing ad) async {
  final l10n = AppLocalizations.of(context);
  final messenger = ScaffoldMessenger.of(context);
  final input = await showDialog<_RepostInput>(
    context: context,
    builder: (_) => _RepostDialog(ad: ad),
  );
  if (input == null) {
    return false;
  }

  try {
    final reposted = await ref
        .read(myAdsRepositoryProvider)
        .repost(
          ad.id,
          priceAmount: input.priceAmount,
          priceBasis: input.priceBasis,
          availableFrom: input.availableFrom,
        );
    // Changes made while the ad was hidden may need a moderator first.
    messenger.showSnackBar(SnackBar(content: Text(reposted.live ? l10n.repostDone : l10n.editHeldMessage)));
    return true;
  } on Exception catch (e) {
    messenger.showSnackBar(SnackBar(content: Text(MyAdsLabels.error(l10n, e))));
    return false;
  } finally {
    if (context.mounted) {
      refreshMyAd(ref, ad.id);
    }
  }
}

class _RepostInput {
  const _RepostInput(this.priceAmount, this.priceBasis, this.availableFrom);

  final num priceAmount;
  final String priceBasis;
  final DateTime availableFrom;
}

/// The repost confirmation: the rent, its basis and the move-in date, filled in from the ad (a past date becomes
/// today), so confirming takes one tap when nothing changed.
class _RepostDialog extends StatefulWidget {
  const _RepostDialog({required this.ad});

  final MyListing ad;

  @override
  State<_RepostDialog> createState() => _RepostDialogState();
}

class _RepostDialogState extends State<_RepostDialog> {
  late final _price = TextEditingController(text: Formatters.decimal(widget.ad.priceAmount).replaceAll(',', ''));
  late String _basis = widget.ad.priceBasis;
  late DateTime _from = _notBeforeToday(widget.ad.availableFrom);
  String? _priceError;

  static DateTime _today() {
    final now = DateTime.now();
    return DateTime(now.year, now.month, now.day);
  }

  static DateTime _notBeforeToday(DateTime date) {
    final day = DateTime(date.year, date.month, date.day);
    final today = _today();
    return day.isBefore(today) ? today : day;
  }

  @override
  void dispose() {
    _price.dispose();
    super.dispose();
  }

  Future<void> _pickDate() async {
    final today = _today();
    final picked = await showDatePicker(
      context: context,
      initialDate: _from,
      firstDate: today,
      lastDate: today.add(const Duration(days: 365)),
    );
    if (picked != null && mounted) {
      setState(() => _from = picked);
    }
  }

  void _confirm() {
    final l10n = AppLocalizations.of(context);
    final amount = num.tryParse(_price.text.trim());
    if (amount == null || amount <= 0) {
      setState(() => _priceError = l10n.repostPriceInvalid);
      return;
    }

    Navigator.of(context).pop(_RepostInput(amount, _basis, _from));
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);

    return AlertDialog(
      title: Text(l10n.repostTitle),
      content: SingleChildScrollView(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          spacing: Space.m,
          children: [
            Text(l10n.repostMessage),
            TextField(
              controller: _price,
              decoration: InputDecoration(
                label: FitText(l10n.rentLabel),
                prefixText: '${Formatters.currencySymbol(widget.ad.currency)} ',
                errorText: _priceError,
              ),
              keyboardType: const TextInputType.numberWithOptions(decimal: true),
              inputFormatters: [FilteringTextInputFormatter.allow(RegExp(r'^\d{0,6}(\.\d{0,2})?'))],
            ),
            DropdownButtonFormField<String>(
              initialValue: _basis,
              decoration: InputDecoration(label: FitText(l10n.priceBasisLabel)),
              items: [
                for (final basis in PriceBasis.values)
                  DropdownMenuItem(value: basis.apiValue, child: Text(basis.label(l10n))),
              ],
              onChanged: (v) => setState(() => _basis = v ?? _basis),
            ),
            ListTile(
              contentPadding: EdgeInsets.zero,
              title: Text(l10n.availableFromLabel),
              subtitle: Text(Formatters.date(_from, l10n.localeName)),
              trailing: const Icon(Icons.edit_calendar_outlined),
              onTap: _pickDate,
            ),
          ],
        ),
      ),
      actions: [
        TextButton(onPressed: () => Navigator.of(context).pop(), child: Text(l10n.dialogCancel)),
        FilledButton(onPressed: _confirm, child: Text(l10n.repostConfirm)),
      ],
    );
  }
}

/// One ad: its state and what it means, the actions it allows now, views and history (FR-LST-08…10).
class MyAdPage extends ConsumerStatefulWidget {
  const MyAdPage({super.key, required this.id});

  final String id;

  @override
  ConsumerState<MyAdPage> createState() => _MyAdPageState();
}

class _MyAdPageState extends ConsumerState<MyAdPage> {
  bool _busy = false;

  Future<void> _run(Future<void> Function() action, {String? done}) async {
    final l10n = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    setState(() => _busy = true);
    try {
      await action();
      messenger.showSnackBar(SnackBar(content: Text(done ?? l10n.adDone)));
    } on Exception catch (e) {
      messenger.showSnackBar(SnackBar(content: Text(MyAdsLabels.error(l10n, e))));
    } finally {
      if (mounted) {
        setState(() => _busy = false);
        refreshMyAd(ref, widget.id);
      }
    }
  }

  Future<void> _command(MyAdCommand command, {String? done}) =>
      _run(() => ref.read(myAdsRepositoryProvider).command(widget.id, command), done: done);

  Future<void> _markRented() async {
    final l10n = AppLocalizations.of(context);
    if (await showConfirmDialog(
      context,
      title: l10n.adMarkRentedTitle,
      message: l10n.adMarkRentedMessage,
      cancelLabel: l10n.dialogCancel,
      confirmLabel: l10n.adActionMarkRented,
    )) {
      await _command(MyAdCommand.markRented);
    }
  }

  Future<void> _delete() async {
    final l10n = AppLocalizations.of(context);
    final confirmed = await showConfirmDialog(
      context,
      title: l10n.adDeleteTitle,
      message: l10n.adDeleteMessage,
      cancelLabel: l10n.dialogCancel,
      confirmLabel: l10n.adActionDelete,
      destructive: true,
    );
    if (!confirmed || !mounted) {
      return;
    }

    final messenger = ScaffoldMessenger.of(context);
    setState(() => _busy = true);
    try {
      await ref.read(myAdsRepositoryProvider).delete(widget.id);
      ref.invalidate(myAdsProvider);
      if (mounted) {
        context.pop();
      }
    } on Exception catch (e) {
      messenger.showSnackBar(SnackBar(content: Text(MyAdsLabels.error(l10n, e))));
      if (mounted) {
        setState(() => _busy = false);
      }
    }
  }

  /// Shares the title, price and basis only (no address), and counts the share for the statistics.
  Future<void> _share(BuildContext button, MyListing ad) async {
    final l10n = AppLocalizations.of(button);
    final box = button.findRenderObject() as RenderBox?;
    final origin = box == null ? null : box.localToGlobal(Offset.zero) & box.size;
    final title = ad.title(l10n.localeName) ?? '';
    final basis = PriceBasis.fromApi(ad.priceBasis)?.label(l10n) ?? ad.priceBasis;
    unawaited(ref.read(myAdsRepositoryProvider).countShare(ad.id).catchError((Object _) {}));
    try {
      await ref
          .read(sharerProvider)
          .shareText(
            l10n.shareText(title, Formatters.money(ad.priceAmount, currency: ad.currency), basis),
            subject: title,
            origin: origin,
          );
    } on Exception {
      // Nothing to tell: the person can simply try again.
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final detail = ref.watch(myAdProvider(widget.id)).keepingData;
    Widget scaffold(Widget body) => PageScaffold(
      appBar: AppBar(title: FitText(l10n.myAdsTitle)),
      body: body,
    );

    return switch (detail) {
      AsyncData(:final value) => scaffold(_body(context, l10n, value.listing)),
      AsyncError(:final error) => scaffold(
        ApiErrorView(error: error, onRetry: () => ref.invalidate(myAdProvider(widget.id))),
      ),
      _ => scaffold(const Loading()),
    };
  }

  Widget _body(BuildContext context, AppLocalizations l10n, MyListing ad) {
    final theme = Theme.of(context);
    final expiry = _expiryLine(l10n, ad);
    final reasons = [for (final r in ad.reviewReasons) ?PostLabels.reviewReason(l10n, r)];
    final repostAt = ad.repostAvailableAt;
    final enabled = !_busy;

    final notes = <String>[
      ?expiry,
      if (ad.state == 'pending_review') l10n.adPendingMessage,
      if (ad.state == 'rejected') l10n.adRejectedMessage,
      if (ad.state == 'paused' && !ad.pausedWithoutAnswer) l10n.adPausedMessage,
      if (ad.can('repost') && repostAt != null && repostAt.isAfter(DateTime.now()))
        l10n.adRepostAvailableOn(_date(l10n, repostAt)),
    ];

    final actions = <Widget>[
      if (ad.can('repost'))
        FilledButton.icon(
          onPressed: enabled && _repostOpen(ad) ? () => repostAd(context, ref, ad) : null,
          icon: const Icon(Icons.refresh),
          label: Text(l10n.adActionRepost),
        ),
      if (ad.can('resubmit'))
        FilledButton.icon(
          onPressed: enabled ? () => _command(MyAdCommand.resubmit) : null,
          icon: const Icon(Icons.send_outlined),
          label: Text(l10n.adActionResubmit),
        ),
      if (ad.can('edit'))
        OutlinedButton.icon(
          onPressed: enabled ? () => context.push(AppRoutes.editAd(ad.id)) : null,
          icon: const Icon(Icons.edit_outlined),
          label: Text(l10n.adActionEdit),
        ),
      if (ad.can('confirm_availability') && !ad.asked)
        OutlinedButton.icon(
          onPressed: enabled ? () => _command(MyAdCommand.confirmAvailability, done: l10n.adConfirmed) : null,
          icon: const Icon(Icons.event_available_outlined),
          label: Text(l10n.adActionConfirmAvailability),
        ),
      if (ad.live)
        Builder(
          builder: (button) => OutlinedButton.icon(
            onPressed: () => _share(button, ad),
            icon: Icon(Icons.adaptive.share_outlined),
            label: Text(l10n.adActionShare),
          ),
        ),
      if (ad.live)
        OutlinedButton.icon(
          onPressed: () => context.go(AppRoutes.listing(ad.id)),
          icon: const Icon(Icons.open_in_new),
          label: Text(l10n.adActionView),
        ),
      if (ad.live)
        OutlinedButton.icon(
          onPressed: () => context.push(AppRoutes.matchingRequests(ad.id)),
          icon: const Icon(Icons.person_search_outlined),
          label: Text(l10n.wantedMatchingButton),
        ),
      if (ad.can('pause'))
        OutlinedButton.icon(
          onPressed: enabled ? () => _command(MyAdCommand.pause) : null,
          icon: const Icon(Icons.pause_circle_outline),
          label: Text(l10n.adActionPause),
        ),
      if (ad.can('resume') && !ad.pausedWithoutAnswer)
        OutlinedButton.icon(
          onPressed: enabled ? () => _command(MyAdCommand.resume) : null,
          icon: const Icon(Icons.play_circle_outline),
          label: Text(l10n.adActionResume),
        ),
      if (ad.can('mark_rented') && !ad.asked)
        OutlinedButton.icon(
          onPressed: enabled ? _markRented : null,
          icon: const Icon(Icons.key_outlined),
          label: Text(l10n.adActionMarkRented),
        ),
      if (ad.can('archive'))
        TextButton.icon(
          onPressed: enabled ? () => _command(MyAdCommand.archive) : null,
          icon: const Icon(Icons.archive_outlined),
          label: Text(l10n.adActionArchive),
        ),
      if (ad.can('delete'))
        TextButton.icon(
          onPressed: enabled ? _delete : null,
          style: TextButton.styleFrom(foregroundColor: theme.colorScheme.error),
          icon: const Icon(Icons.delete_outline),
          label: Text(l10n.adActionDelete),
        ),
    ];

    return RefreshIndicator(
      onRefresh: () async {
        refreshMyAd(ref, ad.id);
        ref
          ..invalidate(myAdStatsProvider(ad.id))
          ..invalidate(appealProvider((AppealSubject.listing, ad.id)));
        await tellWhenReloadFails(context, ref.read(myAdProvider(ad.id).future));
      },
      child: ListView(
        padding: const EdgeInsets.all(Space.l),
        children: [
          Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            spacing: Space.m,
            children: [
              SizedBox.square(dimension: 88, child: PhotoThumbnail(id: ad.coverPhotoId)),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  spacing: Space.xs,
                  children: [
                    Text(ad.title(l10n.localeName) ?? l10n.draftUntitled, style: theme.textTheme.titleMedium),
                    _StateChip(state: ad.state),
                    Text(_price(l10n, ad)),
                  ],
                ),
              ),
            ],
          ),
          const SizedBox(height: Space.m),
          if (ad.asked) ...[
            _Question(
              ad: ad,
              onAvailable: enabled
                  ? () => _command(MyAdCommand.confirmAvailability, done: ad.live ? l10n.adConfirmed : null)
                  : null,
              onRented: enabled ? _markRented : null,
            ),
            const SizedBox(height: Space.m),
          ],
          for (final note in notes)
            Padding(
              padding: const EdgeInsets.only(bottom: Space.xs),
              child: Text(note, style: theme.textTheme.bodyMedium),
            ),
          if (ad.state == 'removed') AppealSection(subject: AppealSubject.listing, id: ad.id),
          if (reasons.isNotEmpty) ...[
            const SizedBox(height: Space.s),
            Text(l10n.adReviewReasonsTitle, style: theme.textTheme.titleSmall),
            for (final reason in reasons) Text('• $reason'),
          ],
          const SizedBox(height: Space.l),
          Wrap(spacing: Space.s, runSpacing: Space.s, children: actions),
          if (ad.publishedAt != null) ...[const SizedBox(height: Space.xl), _StatsSection(id: ad.id)],
          const SizedBox(height: Space.xl),
          _HistorySection(id: ad.id),
        ],
      ),
    );
  }
}

/// "Is the room still available?", with the two answers. Also shown when the ad was paused without an answer.
class _Question extends StatelessWidget {
  const _Question({required this.ad, required this.onAvailable, required this.onRented});

  final MyListing ad;
  final VoidCallback? onAvailable;
  final VoidCallback? onRented;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final by = ad.answerBy;

    return Card(
      margin: EdgeInsets.zero,
      child: Padding(
        padding: const EdgeInsets.all(Space.l),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          spacing: Space.s,
          children: [
            Semantics(header: true, child: Text(l10n.adAskTitle, style: theme.textTheme.titleMedium)),
            Text(by == null ? l10n.adPausedWithoutAnswerMessage : l10n.adAskMessage(_date(l10n, by))),
            Wrap(
              spacing: Space.s,
              runSpacing: Space.s,
              children: [
                FilledButton(onPressed: onAvailable, child: Text(l10n.adActionConfirmAvailability)),
                OutlinedButton(onPressed: onRented, child: Text(l10n.adAnswerRented)),
              ],
            ),
          ],
        ),
      ),
    );
  }
}

/// Views and shares per day for the last 30 days, without anything about who viewed (FR-LST-08).
class _StatsSection extends ConsumerWidget {
  const _StatsSection({required this.id});

  final String id;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final stats = ref.watch(myAdStatsProvider(id)).keepingData;

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      spacing: Space.s,
      children: [
        Text('${l10n.statsTitle} · ${l10n.statsLast30Days}', style: theme.textTheme.titleMedium),
        switch (stats) {
          AsyncData(:final value) => Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            spacing: Space.s,
            children: [
              Text('${l10n.statsViews(value.totalViews)} · ${l10n.statsShares(value.totalShares)}'),
              ExcludeSemantics(
                child: _Bars(days: value.days, color: theme.colorScheme.primary),
              ),
              Text(l10n.statsNote, style: theme.textTheme.bodySmall),
            ],
          ),
          AsyncError() => TextButton(
            onPressed: () => ref.invalidate(myAdStatsProvider(id)),
            child: Text(l10n.tryAgain),
          ),
          _ => const LinearProgressIndicator(),
        },
      ],
    );
  }
}

class _Bars extends StatelessWidget {
  const _Bars({required this.days, required this.color});

  final List<DayStat> days;
  final Color color;

  @override
  Widget build(BuildContext context) {
    final most = days.fold(0, (m, d) => d.views > m ? d.views : m);
    const height = 56.0;

    return SizedBox(
      height: height,
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.end,
        spacing: 2,
        children: [
          for (final day in days)
            Expanded(
              child: Container(
                height: most == 0 ? 1 : 1 + (height - 1) * day.views / most,
                color: day.views == 0 ? color.withValues(alpha: 0.2) : color,
              ),
            ),
        ],
      ),
    );
  }
}

/// What happened to the ad, newest first (FR-LST-10).
class _HistorySection extends ConsumerWidget {
  const _HistorySection({required this.id});

  final String id;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final history = ref.watch(myAdHistoryProvider(id)).keepingData;

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(l10n.historyTitle, style: theme.textTheme.titleMedium),
        switch (history) {
          AsyncData(:final value) => Column(
            children: [
              for (final item in value)
                if (MyAdsLabels.action(l10n, item.action) case final action?)
                  ListTile(
                    contentPadding: EdgeInsets.zero,
                    dense: true,
                    title: Text(_historyTitle(l10n, action, item)),
                    subtitle: Text(_date(l10n, item.at)),
                  ),
            ],
          ),
          AsyncError() => TextButton(
            onPressed: () => ref.invalidate(myAdHistoryProvider(id)),
            child: Text(l10n.tryAgain),
          ),
          _ => const LinearProgressIndicator(),
        },
      ],
    );
  }

  static String _historyTitle(AppLocalizations l10n, String action, ListingHistoryItem item) {
    if (item.changes.contains('photo_removed')) {
      return l10n.historyPhotoRemoved;
    }

    final changes = [for (final c in item.changes) ?MyAdsLabels.change(l10n, c)];
    final price = item.priceAmount;
    return [
      action,
      if (changes.isNotEmpty) changes.join(', '),
      if (price != null && (item.action == 'reposted' || item.changes.contains('price'))) Formatters.money(price),
    ].join(' · ');
  }
}
