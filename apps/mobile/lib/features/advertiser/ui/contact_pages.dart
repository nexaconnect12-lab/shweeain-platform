import 'dart:async';

import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/auth/auth_controller.dart';
import '../../../core/design/tokens.dart';
import '../../../core/routing/app_routes.dart';
import '../../../core/widgets/fit_text.dart';
import '../../../core/widgets/page_scaffold.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../data/advertiser_models.dart';
import '../data/advertiser_repository.dart';
import '../state/advertiser_state.dart';
import 'advertiser_labels.dart';
import 'whatsapp_check.dart';

/// Adds a phone number or messaging account. The server normalises and checks the value; showing it on listings is
/// the advertiser's explicit choice (PDPA purpose).
class AddContactPage extends ConsumerStatefulWidget {
  const AddContactPage({super.key});

  @override
  ConsumerState<AddContactPage> createState() => _AddContactPageState();
}

class _AddContactPageState extends ConsumerState<AddContactPage> {
  ContactKind _kind = ContactKind.phone;
  final _value = TextEditingController();
  bool _show = true;
  bool _saving = false;
  String? _error;

  @override
  void dispose() {
    _value.dispose();
    super.dispose();
  }

  Future<void> _save() async {
    final l10n = AppLocalizations.of(context);
    setState(() {
      _saving = true;
      _error = null;
    });
    try {
      final contact = await ref
          .read(advertiserControllerProvider.notifier)
          .addContact(_kind, _value.text.trim(), showOnListings: _show);
      if (mounted) {
        // Tenants see it only once it is confirmed, so that is the next step.
        if (contact.canVerifyByWhatsApp) {
          context.pushReplacement(AppRoutes.advertiserVerifyContact(contact.id));
        } else {
          context.pop();
        }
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
    final phone = _kind.isPhoneNumber;

    return PageScaffold(
      appBar: AppBar(title: FitText(l10n.contactAdd)),
      body: ListView(
        padding: const EdgeInsets.all(Space.l),
        children: [
          Semantics(header: true, child: Text(l10n.contactKindLabel, style: theme.textTheme.titleSmall)),
          const SizedBox(height: Space.s),
          Wrap(
            spacing: Space.s,
            runSpacing: Space.s,
            children: [
              for (final kind in ContactKind.values)
                ChoiceChip(
                  label: Text(kind.label(l10n)),
                  selected: _kind == kind,
                  onSelected: (_) => setState(() => _kind = kind),
                ),
            ],
          ),
          const SizedBox(height: Space.l),
          TextField(
            controller: _value,
            keyboardType: phone ? TextInputType.phone : TextInputType.text,
            autocorrect: false,
            maxLength: 40,
            inputFormatters: [
              FilteringTextInputFormatter.allow(phone ? RegExp(r'[0-9+ ()\-.]') : RegExp(r'[@A-Za-z0-9_]')),
            ],
            decoration: InputDecoration(
              label: FitText(phone ? l10n.contactValuePhoneLabel : l10n.contactValueTelegramLabel),
              helperText: phone ? l10n.contactValuePhoneHelp : null,
              helperMaxLines: 6,
            ),
            onChanged: (_) => setState(() {}),
          ),
          SwitchListTile(
            value: _show,
            onChanged: (v) => setState(() => _show = v),
            title: Text(l10n.contactShowOnListings),
            subtitle: Text(l10n.contactShowOnListingsHint),
            contentPadding: EdgeInsets.zero,
          ),
          if (_error case final error?)
            Padding(
              padding: const EdgeInsets.only(top: Space.s),
              child: Text(error, style: theme.textTheme.bodyMedium?.copyWith(color: theme.colorScheme.error)),
            ),
          const SizedBox(height: Space.l),
          FilledButton(onPressed: _saving || _value.text.trim().isEmpty ? null : _save, child: Text(l10n.saveButton)),
        ],
      ),
    );
  }
}

/// Sends a one-time code to a contact and checks it. The resend button waits for the server's cooldown.
class VerifyContactPage extends ConsumerStatefulWidget {
  const VerifyContactPage({super.key, required this.contactId});

  final String contactId;

  @override
  ConsumerState<VerifyContactPage> createState() => _VerifyContactPageState();
}

class _VerifyContactPageState extends ConsumerState<VerifyContactPage> {
  final _code = TextEditingController();
  VerificationStarted? _started;
  Timer? _ticker;
  bool _busy = false;
  String? _error;

  @override
  void dispose() {
    _ticker?.cancel();
    _code.dispose();
    super.dispose();
  }

  DateTime _now() => ref.read(authClockProvider)();

  int get _resendSeconds {
    final started = _started;
    if (started == null) {
      return 0;
    }

    final left = started.resendAfter.difference(_now()).inSeconds;
    return left > 0 ? left + 1 : 0;
  }

  Future<void> _send() async {
    final l10n = AppLocalizations.of(context);
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final started = await ref.read(advertiserRepositoryProvider).sendCode(widget.contactId);
      if (!mounted) {
        return;
      }

      setState(() => _started = started);
      _ticker?.cancel();
      _ticker = Timer.periodic(const Duration(seconds: 1), (timer) {
        if (!mounted || _resendSeconds == 0) {
          timer.cancel();
        }

        if (mounted) {
          setState(() {});
        }
      });
    } on Exception catch (e) {
      if (mounted) {
        setState(() => _error = advertiserErrorText(l10n, e));
      }
    } finally {
      if (mounted) {
        setState(() => _busy = false);
      }
    }
  }

  Future<void> _confirm() async {
    final l10n = AppLocalizations.of(context);
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await ref.read(advertiserControllerProvider.notifier).confirmCode(widget.contactId, _code.text);
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(l10n.verifyDone)));
        context.pop();
      }
    } on Exception catch (e) {
      if (mounted) {
        setState(() => _error = advertiserErrorText(l10n, e));
      }
    } finally {
      if (mounted) {
        setState(() => _busy = false);
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final profile = ref.watch(advertiserControllerProvider).value;
    final contact = profile?.contacts.where((c) => c.id == widget.contactId).firstOrNull;
    if (contact != null && contact.canVerifyByWhatsApp) {
      return PageScaffold(
        appBar: AppBar(title: FitText(l10n.verifyTitle)),
        body: ListView(
          padding: const EdgeInsets.all(Space.l),
          children: [WhatsAppCheck(contact: contact)],
        ),
      );
    }

    final started = _started;
    final wait = _resendSeconds;
    final time = started == null
        ? null
        : MaterialLocalizations.of(context).formatTimeOfDay(TimeOfDay.fromDateTime(started.expiresAt.toLocal()));

    return PageScaffold(
      appBar: AppBar(title: FitText(l10n.verifyTitle)),
      body: ListView(
        padding: const EdgeInsets.all(Space.l),
        children: [
          if (contact != null)
            Text(l10n.verifyIntro('${contact.kind.label(l10n)} ${contact.value}'), style: theme.textTheme.bodyLarge),
          const SizedBox(height: Space.l),
          if (started != null && time != null) ...[
            Text(l10n.verifySent(time), style: theme.textTheme.bodyMedium),
            const SizedBox(height: Space.m),
            TextField(
              controller: _code,
              autofocus: true,
              keyboardType: TextInputType.number,
              autofillHints: const [AutofillHints.oneTimeCode],
              maxLength: 6,
              inputFormatters: [FilteringTextInputFormatter.digitsOnly],
              decoration: InputDecoration(label: FitText(l10n.verifyCodeLabel)),
              onChanged: (_) => setState(() {}),
            ),
            const SizedBox(height: Space.s),
            FilledButton(onPressed: _busy || _code.text.length != 6 ? null : _confirm, child: Text(l10n.verifyConfirm)),
            const SizedBox(height: Space.s),
            TextButton(
              onPressed: _busy || wait > 0 ? null : _send,
              child: Text(wait > 0 ? l10n.verifyResendIn(wait) : l10n.verifyResend),
            ),
          ] else
            FilledButton(onPressed: _busy || contact == null ? null : _send, child: Text(l10n.verifySend)),
          if (_error case final error?)
            Padding(
              padding: const EdgeInsets.only(top: Space.m),
              child: Text(error, style: theme.textTheme.bodyMedium?.copyWith(color: theme.colorScheme.error)),
            ),
        ],
      ),
    );
  }
}
