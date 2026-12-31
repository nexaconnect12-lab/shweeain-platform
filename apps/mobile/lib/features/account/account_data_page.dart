import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/api/api_client.dart';
import '../../core/api/api_error_view.dart';
import '../../core/auth/auth_controller.dart';
import '../../core/design/tokens.dart';
import '../../core/format/formatters.dart';
import '../../core/widgets/adaptive_dialog.dart';
import '../../core/widgets/fit_text.dart';
import '../../core/widgets/loading.dart';
import '../../core/widgets/page_scaffold.dart';
import '../../l10n/generated/app_localizations.dart';
import '../advertiser/state/advertiser_state.dart';
import 'data/account_data.dart';

/// "Your data": download a copy, delete the account, or cancel a requested deletion (FR-ACC-05, ADR-0020).
class AccountDataPage extends ConsumerStatefulWidget {
  const AccountDataPage({super.key});

  @override
  ConsumerState<AccountDataPage> createState() => _AccountDataPageState();
}

class _AccountDataPageState extends ConsumerState<AccountDataPage> {
  final _exportButton = GlobalKey();
  bool _busy = false;
  bool _exporting = false;

  @override
  void initState() {
    super.initState();
    // An export left behind (the app was closed while sharing) does not stay on the device.
    unawaited(ref.read(exportFilesProvider).clear());
  }

  /// Runs one action at a time and says in words what went wrong.
  Future<void> _run(Future<String?> Function(AppLocalizations l10n) action) async {
    final l10n = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    setState(() => _busy = true);
    String? message;
    try {
      message = await action(l10n);
    } on ApiException catch (e) {
      message = switch (e) {
        ApiException(code: 'auth.recent_sign_in_required') => l10n.identityExpired,
        ApiException(code: 'profile.deletion_in_progress') => l10n.deleteAccountInProgress,
        ApiException(failure: ApiFailure.offline || ApiFailure.timeout) => l10n.errorOfflineMessage,
        ApiException(failure: ApiFailure.rateLimited) => l10n.errorRateLimitedMessage,
        _ => l10n.errorServerMessage,
      };
    } on Exception {
      message = l10n.errorServerMessage;
    }

    if (mounted) {
      setState(() {
        _busy = false;
        _exporting = false;
      });
    }

    if (message != null && messenger.mounted) {
      messenger.showSnackBar(SnackBar(content: Text(message)));
    }
  }

  /// Null when the person confirmed who they are; otherwise what to tell them.
  Future<({bool confirmed, String? message})> _confirmIdentity(AppLocalizations l10n) async {
    final check = await ref.read(authControllerProvider.notifier).confirmIdentity();
    return (
      confirmed: check == IdentityCheck.confirmed && mounted,
      message: switch (check) {
        IdentityCheck.confirmed || IdentityCheck.cancelled => null,
        IdentityCheck.otherAccount => l10n.identityOtherAccount,
        IdentityCheck.sessionEnded => l10n.sessionEnded,
        IdentityCheck.unavailable => l10n.signInUnavailable,
      },
    );
  }

  Future<void> _export() => _run((l10n) async {
    final identity = await _confirmIdentity(l10n);
    if (!identity.confirmed) {
      return identity.message;
    }

    setState(() => _exporting = true);
    final files = ref.read(exportFilesProvider);
    final auth = ref.read(authControllerProvider.notifier);
    final session = auth.session;
    try {
      final path = await ref.read(accountDataRepositoryProvider).export(files);
      if (!mounted || !auth.isCurrent(session)) {
        await files.clear();
        return null;
      }

      final box = _exportButton.currentContext?.findRenderObject() as RenderBox?;
      await files.share(path, origin: box == null ? null : box.localToGlobal(Offset.zero) & box.size);
    } on Object {
      await files.clear();
      rethrow;
    }

    // Not deleted here: the app that received it may still be reading. See DeviceExportFiles.
    return null;
  });

  Future<void> _delete(AccountDataState data) async {
    final l10n = AppLocalizations.of(context);
    final confirmed = await showConfirmDialog(
      context,
      title: l10n.deleteAccountConfirmTitle,
      message: l10n.deleteAccountConfirmMessage(data.graceDays),
      cancelLabel: l10n.dialogCancel,
      confirmLabel: l10n.deleteAccountButton,
      destructive: true,
    );
    if (!confirmed || !mounted) {
      return;
    }

    await _run((l10n) async {
      final identity = await _confirmIdentity(l10n);
      if (!identity.confirmed) {
        return identity.message;
      }

      await ref.read(accountDataRepositoryProvider).requestDeletion();
      _reload();
      return null;
    });
  }

  /// A planned deletion also decides whether the user may post, so the advertiser profile is read again.
  void _reload() {
    ref
      ..invalidate(accountDataProvider)
      ..invalidate(advertiserControllerProvider);
  }

  Future<void> _cancelDeletion() => _run((l10n) async {
    await ref.read(accountDataRepositoryProvider).cancelDeletion();
    _reload();
    return l10n.deleteAccountCancelled;
  });

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final data = ref.watch(accountDataProvider);
    return PageScaffold(
      appBar: AppBar(title: FitText(l10n.accountDataTitle)),
      body: switch (data) {
        AsyncData(:final value) => _content(context, l10n, value),
        AsyncError(:final error) => ApiErrorView(error: error, onRetry: () => ref.invalidate(accountDataProvider)),
        _ => const Loading(),
      },
    );
  }

  Widget _content(BuildContext context, AppLocalizations l10n, AccountDataState data) {
    final theme = Theme.of(context);
    Widget heading(String text) => Semantics(header: true, child: Text(text, style: theme.textTheme.titleMedium));
    final scheduled = data.deletionScheduledFor;
    final language = Localizations.localeOf(context).languageCode;
    return ListView(
      padding: const EdgeInsets.all(Space.l),
      children: [
        heading(l10n.exportTitle),
        const SizedBox(height: Space.s),
        Text(l10n.exportMessage),
        const SizedBox(height: Space.s),
        Text(l10n.exportPrivate),
        const SizedBox(height: Space.m),
        FilledButton.tonal(
          key: _exportButton,
          onPressed: _busy ? null : _export,
          child: Text(_exporting ? l10n.exportWorking : l10n.exportButton),
        ),
        if (_exporting)
          const Padding(
            padding: EdgeInsets.only(top: Space.s),
            child: LinearProgressIndicator(),
          ),
        const Divider(height: Space.xl * 2),
        heading(scheduled == null ? l10n.deleteAccountTitle : l10n.deleteAccountPendingTitle),
        const SizedBox(height: Space.s),
        if (scheduled != null) ...[
          Text(
            l10n.deleteAccountPendingMessage(
              Formatters.date(scheduled.toLocal(), language),
              Formatters.date(data.deletionLatest!.toLocal(), language),
            ),
          ),
          const SizedBox(height: Space.m),
          FilledButton(onPressed: _busy ? null : _cancelDeletion, child: Text(l10n.deleteAccountCancel)),
        ] else ...[
          Text(l10n.deleteAccountErased),
          const SizedBox(height: Space.s),
          Text(l10n.deleteAccountGrace(data.graceDays)),
          const SizedBox(height: Space.s),
          Text(l10n.deleteAccountKept),
          const SizedBox(height: Space.s),
          Text(l10n.deleteAccountDelay(data.maxDays)),
          const SizedBox(height: Space.m),
          OutlinedButton(
            style: OutlinedButton.styleFrom(foregroundColor: theme.colorScheme.error),
            onPressed: _busy ? null : () => _delete(data),
            child: Text(l10n.deleteAccountButton),
          ),
        ],
      ],
    );
  }
}
