import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/design/tokens.dart';
import '../../../core/share/web_page.dart';
import '../../../core/share/whatsapp.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../data/advertiser_models.dart';
import '../data/advertiser_repository.dart';
import '../state/advertiser_state.dart';
import 'advertiser_labels.dart';

/// Confirms a WhatsApp number by a message from it (ADR-0033): WhatsApp opens with our number and a code, the person
/// presses Send, and coming back the page asks the server until the message has arrived.
class WhatsAppCheck extends ConsumerStatefulWidget {
  const WhatsAppCheck({super.key, required this.contact});

  final ContactChannel contact;

  @override
  ConsumerState<WhatsAppCheck> createState() => _WhatsAppCheckState();
}

class _WhatsAppCheckState extends ConsumerState<WhatsAppCheck> {
  static const _every = Duration(seconds: 3);

  /// Asks for one minute after opening WhatsApp or coming back, then only on the button.
  static const _times = 20;

  late final AppLifecycleListener _lifecycle;
  Timer? _timer;
  int _left = 0;
  bool _opened = false;
  bool _busy = false;
  bool _asking = false;
  String? _error;

  @override
  void initState() {
    super.initState();
    _lifecycle = AppLifecycleListener(
      onResume: () {
        if (_opened) {
          _watch();
          unawaited(_ask());
        }
      },
    );
  }

  @override
  void dispose() {
    _timer?.cancel();
    _lifecycle.dispose();
    super.dispose();
  }

  Future<void> _open() async {
    final l10n = AppLocalizations.of(context);
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final started = await ref.read(advertiserRepositoryProvider).startWhatsAppCheck(widget.contact.id);
      if (!mounted) {
        return;
      }

      _opened = true;
      _watch();
      await openPageOrShowAddress(context, ref, whatsAppLink(started.number, l10n.whatsAppCheckText(started.code)));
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

  void _watch() {
    _left = _times;
    _timer ??= Timer.periodic(_every, (timer) {
      if (_left-- <= 0) {
        timer.cancel();
        _timer = null;
      } else {
        unawaited(_ask());
      }
    });
  }

  /// Whether the message has arrived. [tell] says so when it has not; a failed request is tried again by itself.
  Future<void> _ask({bool tell = false}) async {
    if (_asking) {
      return;
    }

    _asking = true;
    final l10n = AppLocalizations.of(context);
    try {
      await ref.read(advertiserControllerProvider.notifier).reload();
      if (!mounted) {
        return;
      }

      final now = ref.read(advertiserControllerProvider).value?.contacts.where((c) => c.id == widget.contact.id);
      if (now?.firstOrNull?.verified ?? false) {
        _timer?.cancel();
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(l10n.verifyDone)));
        context.pop();
      } else if (tell) {
        setState(() => _error = l10n.whatsAppCheckNotYet);
      }
    } on Exception catch (e) {
      if (tell && mounted) {
        setState(() => _error = advertiserErrorText(l10n, e));
      }
    } finally {
      _asking = false;
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Text(l10n.whatsAppCheckIntro(widget.contact.value), style: theme.textTheme.bodyLarge),
        const SizedBox(height: Space.l),
        FilledButton.icon(
          onPressed: _busy ? null : _open,
          icon: Icon(widget.contact.kind.icon),
          label: Text(l10n.whatsAppCheckButton),
        ),
        if (_opened) ...[
          const SizedBox(height: Space.l),
          Semantics(liveRegion: true, child: Text(l10n.whatsAppCheckWaiting, style: theme.textTheme.bodyMedium)),
          const SizedBox(height: Space.s),
          OutlinedButton(onPressed: () => _ask(tell: true), child: Text(l10n.whatsAppCheckAgain)),
        ],
        if (_error case final error?)
          Padding(
            padding: const EdgeInsets.only(top: Space.m),
            child: Text(error, style: theme.textTheme.bodyMedium?.copyWith(color: theme.colorScheme.error)),
          ),
      ],
    );
  }
}
