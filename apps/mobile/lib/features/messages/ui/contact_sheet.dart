import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api/api_client.dart';
import '../../../core/auth/auth_controller.dart';
import '../../../core/design/tokens.dart';
import '../../../core/routing/app_routes.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../wanted/ui/wanted_labels.dart';
import '../data/messaging_models.dart';
import '../data/messaging_repository.dart';

/// The channels a listing can offer besides in-app chat (Phase 12 contact kinds).
const externalChannels = {'phone', 'whatsapp', 'telegram', 'viber'};

/// "Contact the advertiser" (FR-MSG-01, FR-MSG-03): message in the app, or see the contact details the advertiser
/// verified and agreed to show. Details are fetched one listing at a time, on tap, and only for signed-in people.
Future<void> showContactSheet(
  BuildContext context, {
  required String listingId,
  required String? title,
  required List<String> channels,
}) => showModalBottomSheet<void>(
  context: context,
  isScrollControlled: true,
  showDragHandle: true,
  builder: (_) => ContactSheet(listingId: listingId, title: title, channels: channels),
);

class ContactSheet extends ConsumerStatefulWidget {
  const ContactSheet({super.key, required this.listingId, required this.title, required this.channels});

  final String listingId;
  final String? title;
  final List<String> channels;

  @override
  ConsumerState<ContactSheet> createState() => _ContactSheetState();
}

class _ContactSheetState extends ConsumerState<ContactSheet> {
  bool _loading = false;
  List<ContactChannel>? _revealed;
  String? _error;

  Future<void> _reveal() async {
    final l10n = AppLocalizations.of(context);
    setState(() {
      _loading = true;
      _error = null;
    });
    try {
      final channels = await ref.read(messagingRepositoryProvider).revealContact(widget.listingId);
      if (mounted) {
        setState(() => _revealed = channels);
      }
    } on ApiException catch (e) {
      if (mounted) {
        setState(
          () => _error = switch (e) {
            ApiException(code: 'messaging.daily_limit') ||
            ApiException(failure: ApiFailure.rateLimited) => l10n.contactRevealLimit,
            ApiException(code: 'messaging.blocked') => l10n.messagesErrorBlocked,
            ApiException(code: 'messaging.own_subject') => l10n.messagesErrorOwnAd,
            ApiException(code: 'messaging.email_unverified') => l10n.messagesErrorUnverified,
            ApiException(code: 'messaging.subject_unavailable') => l10n.messagesErrorUnavailable,
            _ => l10n.errorServerMessage,
          },
        );
      }
    } on Exception {
      if (mounted) {
        setState(() => _error = l10n.errorServerMessage);
      }
    } finally {
      if (mounted) {
        setState(() => _loading = false);
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final signedIn = ref.watch(authControllerProvider.select((auth) => auth.signedIn));
    final chat = widget.channels.contains('in_app_chat');
    final external = widget.channels.any(externalChannels.contains);
    final revealed = _revealed;

    return SafeArea(
      child: Padding(
        padding: const EdgeInsets.fromLTRB(Space.l, 0, Space.l, Space.l),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(l10n.contactTitle, style: theme.textTheme.titleLarge),
            const SizedBox(height: Space.m),
            if (!signedIn) ...[
              Text(l10n.contactSignIn),
              const SizedBox(height: Space.m),
              FilledButton(
                onPressed: () => ref.read(authControllerProvider.notifier).signIn(),
                child: Text(l10n.signInButton),
              ),
            ] else ...[
              if (chat)
                FilledButton.icon(
                  onPressed: () {
                    Navigator.of(context).pop();
                    context.push(AppRoutes.newMessage(SubjectKind.listing.wire, widget.listingId), extra: widget.title);
                  },
                  icon: const Icon(Icons.chat_bubble_outline),
                  label: Text(l10n.contactMessage),
                ),
              if (chat && external) const SizedBox(height: Space.s),
              if (external && revealed == null)
                OutlinedButton.icon(
                  onPressed: _loading ? null : _reveal,
                  icon: _loading
                      ? const SizedBox.square(dimension: 18, child: CircularProgressIndicator(strokeWidth: 2))
                      : const Icon(Icons.contact_phone_outlined),
                  label: Text(l10n.contactShowDetails),
                ),
              if (!chat && !external) Text(l10n.contactNone),
              if (_error != null) ...[
                const SizedBox(height: Space.s),
                Text(_error!, style: TextStyle(color: theme.colorScheme.error)),
              ],
              if (revealed != null) ...[
                if (revealed.isEmpty)
                  Text(l10n.contactNone)
                else ...[
                  for (final c in revealed) _ChannelTile(channel: c),
                  const SizedBox(height: Space.s),
                  Text(l10n.contactDetailsNote, style: theme.textTheme.bodySmall),
                ],
              ],
            ],
          ],
        ),
      ),
    );
  }
}

class _ChannelTile extends StatelessWidget {
  const _ChannelTile({required this.channel});

  final ContactChannel channel;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final icon = switch (channel.kind) {
      'phone' => Icons.phone_outlined,
      _ => Icons.chat_outlined,
    };
    return ListTile(
      contentPadding: EdgeInsets.zero,
      leading: Icon(icon),
      title: Text(WantedLabels.channel(l10n, channel.kind)),
      subtitle: SelectableText(channel.value),
      trailing: IconButton(
        tooltip: l10n.contactCopy,
        icon: const Icon(Icons.copy),
        onPressed: () async {
          await Clipboard.setData(ClipboardData(text: channel.value));
          if (context.mounted) {
            ScaffoldMessenger.of(context)
              ..hideCurrentSnackBar()
              ..showSnackBar(SnackBar(content: Text(l10n.contactCopied)));
          }
        },
      ),
    );
  }
}
