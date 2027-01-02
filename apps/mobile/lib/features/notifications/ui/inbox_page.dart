import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api/api_error_view.dart';
import '../../../core/auth/auth_controller.dart';
import '../../../core/design/tokens.dart';
import '../../../core/design/typography.dart';
import '../../../core/format/formatters.dart';
import '../../../core/routing/app_routes.dart';
import '../../../core/widgets/empty_picture.dart';
import '../../../core/widgets/empty_state.dart';
import '../../../core/widgets/fit_text.dart';
import '../../../core/widgets/loading.dart';
import '../../../core/widgets/page_scaffold.dart';
import '../../../core/widgets/reload_when_shown.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../data/notification_models.dart';
import '../data/push_registrar.dart';
import '../state/notification_state.dart';

/// The in-app inbox (FR-NTF-01): saved-search alerts, people looking for a room like the advertiser's, expiry
/// reminders and moderation notices. Everything here also arrives as a push once push is set up; the inbox has it
/// even when pushes are off.
class InboxPage extends ConsumerWidget {
  const InboxPage({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final signedIn = ref.watch(authControllerProvider.select((auth) => auth.signedIn));
    final inbox = signedIn ? ref.watch(inboxProvider) : null;
    final hasUnread = (inbox?.value?.unreadCount ?? 0) > 0;

    return PageScaffold(
      appBar: AppBar(
        title: FitText(l10n.inboxTitle),
        actions: [
          if (hasUnread)
            IconButton(
              tooltip: l10n.inboxMarkAllRead,
              icon: const Icon(Icons.done_all),
              onPressed: () => ref.read(inboxProvider.notifier).markAllRead().catchError((_) {}),
            ),
          if (signedIn)
            IconButton(
              tooltip: l10n.notificationSettingsOpen,
              icon: const Icon(Icons.settings_outlined),
              onPressed: () => context.push(AppRoutes.notificationSettings),
            ),
        ],
      ),
      body: switch (inbox) {
        null => EmptyState(
          scene: EmptyScene.notes,
          icon: Icons.notifications_none,
          title: l10n.accountSignInTitle,
          message: l10n.inboxSignInMessage,
          action: FilledButton(
            onPressed: () => ref.read(authControllerProvider.notifier).signIn(),
            child: Text(l10n.signInButton),
          ),
        ),
        AsyncData(:final value) when value.items.isEmpty => EmptyState(
          scene: EmptyScene.notes,
          icon: Icons.notifications_none,
          title: l10n.inboxEmptyTitle,
          message: l10n.inboxEmptyMessage,
        ),
        AsyncData(:final value) => RefreshIndicator(
          onRefresh: () => ref.refresh(inboxProvider.future),
          child: ListView(
            children: [
              for (final item in value.items) _InboxTile(item: item),
              if (value.nextCursor != null)
                Padding(
                  padding: const EdgeInsets.all(Space.l),
                  child: OutlinedButton(
                    onPressed: () => ref.read(inboxProvider.notifier).loadMore(),
                    child: Text(l10n.inboxLoadMore),
                  ),
                ),
            ],
          ),
        ),
        AsyncError(:final error) => ApiErrorView(error: error, onRetry: () => ref.invalidate(inboxProvider)),
        _ => const Loading(),
      },
    );
  }
}

class _InboxTile extends ConsumerWidget {
  const _InboxTile({required this.item});

  final InboxItem item;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final language = Localizations.localeOf(context).languageCode;
    final (icon, title, subtitle) = switch (item.kind) {
      NotificationKind.savedSearchMatch => (
        Icons.bookmark_outline,
        l10n.inboxSavedSearchTitle(item.savedSearchName ?? ''),
        item.title(language) ?? l10n.inboxSavedSearchMessage,
      ),
      NotificationKind.wantedMatch => (Icons.person_search_outlined, l10n.inboxWantedTitle, l10n.inboxWantedMessage),
      NotificationKind.expiryReminder => switch (item.step) {
        'ask' => (Icons.event_available_outlined, l10n.adAskTitle, l10n.inboxAskMessage),
        'paused' => (Icons.pause_circle_outline, l10n.inboxPausedTitle, l10n.inboxPausedMessage),
        _ => (Icons.schedule, l10n.inboxExpiryTitle, l10n.inboxExpiryMessage),
      },
      NotificationKind.moderationNotice => (
        item.decision == 'restored' ? Icons.verified_user_outlined : Icons.gpp_maybe_outlined,
        _moderationTitle(l10n, item),
        _moderationMessage(l10n, item),
      ),
    };
    final target = switch (item.kind) {
      NotificationKind.savedSearchMatch when item.listingId != null => AppRoutes.listing(item.listingId!),
      NotificationKind.wantedMatch when item.listingId != null => AppRoutes.matchingRequests(item.listingId!),
      NotificationKind.expiryReminder when item.listingId != null => AppRoutes.myAd(item.listingId!),
      // The owner's own list: a removed ad may no longer open on its own.
      NotificationKind.moderationNotice => _isRequest(item) ? AppRoutes.myWanted : AppRoutes.myAds,
      _ => null,
    };

    return Semantics(
      label: item.read ? null : l10n.inboxUnread,
      child: ListTile(
        leading: Icon(icon, color: item.read ? null : theme.colorScheme.primary),
        title: Text(title, style: item.read ? null : withWeight(theme.textTheme.bodyLarge!, FontWeight.w600)),
        subtitle: Text('$subtitle\n${Formatters.date(item.createdAt.toLocal(), language)}'),
        isThreeLine: true,
        trailing: item.read ? null : Badge(backgroundColor: theme.colorScheme.primary, smallSize: 10),
        onTap: () {
          ref.read(inboxProvider.notifier).markRead(item.id).catchError((_) {});
          if (target != null) {
            context.push(target);
          }
        },
      ),
    );
  }
}

bool _isRequest(InboxItem item) => item.subjectKind == 'wanted_request';

/// Any decision this app does not know reads as removed (the strongest outcome), so a newer one is never understated.
String _moderationTitle(AppLocalizations l10n, InboxItem item) => switch ((_isRequest(item), item.decision)) {
  (false, 'rejected') => l10n.inboxModerationListingRejectedTitle,
  (false, 'photo_removed') => l10n.inboxModerationListingPhotoTitle,
  (false, 'restored') => l10n.inboxModerationListingRestoredTitle,
  (false, 'appeal_declined') => l10n.inboxModerationListingDeclinedTitle,
  (false, _) => l10n.inboxModerationListingRemovedTitle,
  (true, 'rejected') => l10n.inboxModerationRequestRejectedTitle,
  (true, 'restored') => l10n.inboxModerationRequestRestoredTitle,
  (true, 'appeal_declined') => l10n.inboxModerationRequestDeclinedTitle,
  (true, _) => l10n.inboxModerationRequestRemovedTitle,
};

String _moderationMessage(AppLocalizations l10n, InboxItem item) {
  final reason = moderationReason(l10n, item.reason);
  return switch (item.decision) {
    'rejected' => l10n.inboxModerationRejectedMessage(reason),
    'restored' => l10n.inboxModerationRestoredMessage,
    'appeal_declined' => l10n.appealDeclined,
    _ => l10n.inboxModerationRemovedMessage(reason),
  };
}

/// A moderation reason code in the reader's language; codes this app does not know read "other".
String moderationReason(AppLocalizations l10n, String? code) => switch (code) {
  'misleading' => l10n.moderationReasonMisleading,
  'prohibited' => l10n.moderationReasonProhibited,
  'duplicate' => l10n.moderationReasonDuplicate,
  'discriminatory' => l10n.moderationReasonDiscriminatory,
  'scam' => l10n.moderationReasonScam,
  'poor_quality' => l10n.moderationReasonPoorQuality,
  'already_rented' => l10n.moderationReasonAlreadyRented,
  _ => l10n.moderationReasonOther,
};

/// The bell with the number of unread items; opens the inbox.
class InboxBell extends StatelessWidget {
  const InboxBell({super.key});

  @override
  Widget build(BuildContext context) =>
      ReloadWhenShown(providers: [unreadCountProvider], every: inboxPollInterval, child: const _BellButton());
}

class _BellButton extends ConsumerWidget {
  const _BellButton();

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final unread = ref.watch(unreadCountProvider).value ?? 0;
    return IconButton(
      tooltip: unread > 0 ? l10n.inboxBellUnread(unread) : l10n.inboxTitle,
      onPressed: () => context.push(AppRoutes.inbox),
      icon: ExcludeSemantics(
        child: Badge.count(count: unread, isLabelVisible: unread > 0, child: const Icon(Icons.notifications_none)),
      ),
    );
  }
}

/// Which pushes the person gets. The inbox keeps everything regardless.
class NotificationSettingsPage extends ConsumerWidget {
  const NotificationSettingsPage({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final preferences = ref.watch(notificationPreferencesProvider);
    final access = ref.watch(deviceRegistrationProvider).value;
    // Some Android phones stop apps in the background, and a stopped app gets no pushes. No app can change that.
    final mayBeStopped = access == PushAccess.allowed && ref.watch(pushSourceProvider).platform == 'android';
    Future<void> change(Future<void> Function(PreferencesNotifier n) action) async {
      try {
        await action(ref.read(notificationPreferencesProvider.notifier));
      } on Exception {
        if (context.mounted) {
          ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(l10n.errorServerMessage)));
        }
      }
    }

    return PageScaffold(
      appBar: AppBar(title: FitText(l10n.notificationSettingsTitle)),
      body: switch (preferences) {
        AsyncData(:final value) => ListView(
          children: [
            Padding(
              padding: const EdgeInsets.fromLTRB(Space.l, Space.m, Space.l, Space.s),
              child: Text(l10n.notificationSettingsIntro),
            ),
            if (access == PushAccess.denied)
              _PhoneSettingsCard(text: l10n.notificationBlocked, open: ref.read(openPhoneNotificationSettingsProvider)),
            SwitchListTile(
              title: Text(l10n.notificationPushEnabled),
              subtitle: Text(l10n.notificationQuietHours),
              value: value.pushEnabled,
              onChanged: (v) => change((n) => n.change(pushEnabled: v)),
            ),
            const Divider(),
            SwitchListTile(
              title: Text(l10n.notificationSavedSearches),
              value: value.savedSearchAlerts,
              onChanged: value.pushEnabled ? (v) => change((n) => n.change(savedSearchAlerts: v)) : null,
            ),
            SwitchListTile(
              title: Text(l10n.notificationWanted),
              value: value.wantedAlerts,
              onChanged: value.pushEnabled ? (v) => change((n) => n.change(wantedAlerts: v)) : null,
            ),
            SwitchListTile(
              title: Text(l10n.notificationExpiry),
              value: value.expiryReminders,
              onChanged: value.pushEnabled ? (v) => change((n) => n.change(expiryReminders: v)) : null,
            ),
            SwitchListTile(
              title: Text(l10n.notificationMessages),
              value: value.messages,
              onChanged: value.pushEnabled ? (v) => change((n) => n.change(messages: v)) : null,
            ),
            SwitchListTile(
              title: Text(l10n.notificationMessageText),
              subtitle: Text(l10n.notificationMessageTextHint),
              value: value.messageText,
              onChanged: value.pushEnabled && value.messages ? (v) => change((n) => n.change(messageText: v)) : null,
            ),
            if (mayBeStopped)
              _PhoneSettingsCard(
                title: l10n.notificationHelpTitle,
                text: l10n.notificationHelp,
                open: ref.read(openPhoneAppSettingsProvider),
              ),
          ],
        ),
        AsyncError(:final error) => ApiErrorView(
          error: error,
          onRetry: () => ref.invalidate(notificationPreferencesProvider),
        ),
        _ => const Loading(),
      },
    );
  }
}

/// Something to change in the phone's settings, with a button that opens them.
class _PhoneSettingsCard extends StatelessWidget {
  const _PhoneSettingsCard({this.title, required this.text, required this.open});

  final String? title;
  final String text;
  final Future<bool> Function() open;

  @override
  Widget build(BuildContext context) => Card(
    margin: const EdgeInsets.fromLTRB(Space.l, Space.s, Space.l, Space.m),
    child: Padding(
      padding: const EdgeInsets.all(Space.l),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          if (title case final title?) ...[
            Text(title, style: Theme.of(context).textTheme.titleSmall),
            const SizedBox(height: Space.s),
          ],
          Text(text),
          const SizedBox(height: Space.m),
          OutlinedButton(onPressed: open, child: Text(AppLocalizations.of(context).notificationBlockedButton)),
        ],
      ),
    ),
  );
}
