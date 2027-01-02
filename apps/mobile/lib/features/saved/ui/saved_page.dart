import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api/api_client.dart';
import '../../../core/api/api_error_view.dart';
import '../../../core/auth/auth_controller.dart';
import '../../../core/design/large_text.dart';
import '../../../core/design/tokens.dart';
import '../../../core/routing/app_routes.dart';
import '../../../core/widgets/adaptive_dialog.dart';
import '../../../core/widgets/empty_picture.dart';
import '../../../core/widgets/empty_state.dart';
import '../../../core/widgets/fit_text.dart';
import '../../../core/widgets/loading.dart';
import '../../../core/widgets/page_scaffold.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../search/data/search_filter.dart';
import '../../search/state/search_state.dart';
import '../../search/ui/search_page.dart';
import '../data/saved_models.dart';
import '../state/saved_state.dart';

/// Saved rooms and saved searches (FR-TEN-01, FR-SRCH-17), synced to the account. Signed-in users only.
class SavedPage extends ConsumerWidget {
  const SavedPage({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final auth = ref.watch(authControllerProvider);
    if (!auth.signedIn) {
      return PageScaffold(
        appBar: AppBar(title: FitText(l10n.savedTitle)),
        body: EmptyState(
          icon: Icons.favorite_border,
          title: l10n.accountSignInTitle,
          message: l10n.savedSignInMessage,
          action: FilledButton(
            onPressed: auth.busy ? null : () => ref.read(authControllerProvider.notifier).signIn(),
            child: Text(l10n.signInButton),
          ),
        ),
      );
    }

    return DefaultTabController(
      length: 2,
      child: PageScaffold(
        appBar: AppBar(
          title: FitText(l10n.savedTitle),
          bottom: TabBar(
            // Large words do not fit side by side.
            isScrollable: isLargeText(context),
            tabAlignment: isLargeText(context) ? TabAlignment.start : null,
            tabs: [
              Tab(height: tabHeight(context), text: l10n.savedRoomsTab),
              Tab(height: tabHeight(context), text: l10n.savedSearchesTab),
            ],
          ),
        ),
        body: const TabBarView(children: [_SavedRooms(), _SavedSearches()]),
      ),
    );
  }
}

class _SavedRooms extends ConsumerWidget {
  const _SavedRooms();

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    return switch (ref.watch(savedRoomsProvider)) {
      AsyncData(:final value) when value.items.isEmpty => EmptyState(
        icon: Icons.favorite_border,
        title: l10n.savedRoomsEmptyTitle,
        message: l10n.savedRoomsEmptyMessage,
        action: FilledButton.tonal(onPressed: () => context.go(AppRoutes.search), child: Text(l10n.emptyFindRooms)),
      ),
      AsyncData(:final value) => RefreshIndicator(
        onRefresh: () => ref.refresh(savedRoomsProvider.future),
        child: ListView(
          padding: const EdgeInsets.symmetric(vertical: Space.m),
          children: [
            for (final room in value.items)
              Padding(
                padding: const EdgeInsets.fromLTRB(Space.l, 0, Space.l, Space.m),
                child: room.available && room.listing != null
                    ? ResultCard(item: room.listing!)
                    : _UnavailableRoom(listingId: room.listingId),
              ),
            if (value.nextCursor != null)
              Padding(
                padding: const EdgeInsets.all(Space.l),
                child: OutlinedButton(
                  onPressed: () => ref.read(savedRoomsProvider.notifier).loadMore(),
                  child: Text(l10n.loadMoreButton),
                ),
              ),
          ],
        ),
      ),
      AsyncError(:final error) => ApiErrorView(error: error, onRetry: () => ref.invalidate(savedRoomsProvider)),
      _ => const Loading(),
    };
  }
}

/// A saved room that is no longer live (rented, expired, removed): kept until the person removes it.
class _UnavailableRoom extends ConsumerWidget {
  const _UnavailableRoom({required this.listingId});

  final String listingId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    return Card(
      child: ListTile(
        leading: const Icon(Icons.block),
        title: Text(l10n.savedRoomUnavailableTitle),
        subtitle: Text(l10n.savedRoomUnavailableMessage),
        trailing: IconButton(
          tooltip: l10n.savedRemove,
          icon: const Icon(Icons.delete_outline),
          onPressed: () async {
            try {
              await ref.read(savedIdsProvider.notifier).setSaved(listingId, saved: false);
            } on Exception catch (e) {
              if (context.mounted) {
                ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(savedError(l10n, e))));
              }
            }
          },
        ),
      ),
    );
  }
}

class _SavedSearches extends ConsumerWidget {
  const _SavedSearches();

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    return switch (ref.watch(savedSearchesProvider)) {
      AsyncData(:final value) when value.isEmpty => EmptyState(
        scene: EmptyScene.notes,
        icon: Icons.bookmark_border,
        title: l10n.savedSearchesEmptyTitle,
        message: l10n.savedSearchesEmptyMessage,
        action: FilledButton.tonal(onPressed: () => context.go(AppRoutes.search), child: Text(l10n.emptyFindRooms)),
      ),
      AsyncData(:final value) => ListView(
        padding: const EdgeInsets.symmetric(vertical: Space.s),
        children: [for (final search in value) _SavedSearchTile(search: search)],
      ),
      AsyncError(:final error) => ApiErrorView(error: error, onRetry: () => ref.invalidate(savedSearchesProvider)),
      _ => const Loading(),
    };
  }
}

class _SavedSearchTile extends ConsumerWidget {
  const _SavedSearchTile({required this.search});

  final SavedSearch search;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final notifier = ref.read(savedSearchesProvider.notifier);
    Future<void> run(Future<void> Function() action) async {
      try {
        await action();
      } on Exception catch (e) {
        if (context.mounted) {
          ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(savedError(l10n, e))));
        }
      }
    }

    final frequency = search.frequency == AlertFrequency.instant
        ? l10n.alertFrequencyInstant
        : l10n.alertFrequencyDaily;
    return ListTile(
      title: Text(search.name),
      subtitle: Text(search.alertsEnabled ? l10n.savedSearchAlertsOn(frequency) : l10n.savedSearchAlertsOff),
      onTap: () {
        // Opens the results; the search page's sort is kept.
        final current = ref.read(searchFilterProvider);
        ref.read(searchFilterProvider.notifier).apply(search.filter.copyWith(sort: current.sort));
        context.go(AppRoutes.results);
      },
      trailing: PopupMenuButton<String>(
        tooltip: l10n.savedSearchOptions,
        onSelected: (action) => switch (action) {
          'alerts' => run(() => notifier.change(search.id, alertsEnabled: !search.alertsEnabled)),
          'instant' => run(() => notifier.change(search.id, frequency: AlertFrequency.instant, alertsEnabled: true)),
          'daily' => run(() => notifier.change(search.id, frequency: AlertFrequency.daily, alertsEnabled: true)),
          'delete' => run(() async {
            final confirmed = await showConfirmDialog(
              context,
              title: l10n.savedSearchDeleteTitle,
              message: l10n.savedSearchDeleteMessage(search.name),
              cancelLabel: l10n.dialogCancel,
              confirmLabel: l10n.savedRemove,
            );
            if (confirmed) {
              await notifier.remove(search.id);
            }
          }),
          _ => null,
        },
        itemBuilder: (_) => [
          PopupMenuItem(
            value: 'alerts',
            child: Text(search.alertsEnabled ? l10n.savedSearchTurnAlertsOff : l10n.savedSearchTurnAlertsOn),
          ),
          CheckedPopupMenuItem(
            value: 'instant',
            checked: search.alertsEnabled && search.frequency == AlertFrequency.instant,
            child: Text(l10n.alertFrequencyInstant),
          ),
          CheckedPopupMenuItem(
            value: 'daily',
            checked: search.alertsEnabled && search.frequency == AlertFrequency.daily,
            child: Text(l10n.alertFrequencyDaily),
          ),
          PopupMenuItem(value: 'delete', child: Text(l10n.savedRemove)),
        ],
      ),
    );
  }
}

/// The heart on a listing: saves or removes it. Signed out, it explains that saving needs an account.
class SaveRoomButton extends ConsumerWidget {
  const SaveRoomButton({super.key, required this.listingId, this.onPhoto = false});

  final String listingId;

  /// On a card: a filled background keeps the heart visible on any photo.
  final bool onPhoto;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final scheme = Theme.of(context).colorScheme;
    final signedIn = ref.watch(authControllerProvider.select((auth) => auth.signedIn));
    final saved = ref.watch(savedIdsProvider).value?.contains(listingId) ?? false;
    return IconButton(
      tooltip: saved ? l10n.savedRemoveRoom : l10n.savedSaveRoom,
      isSelected: saved,
      style: onPhoto
          ? IconButton.styleFrom(
              backgroundColor: scheme.surface,
              foregroundColor: saved ? scheme.primary : scheme.onSurface,
            )
          : null,
      icon: const Icon(Icons.favorite_border),
      selectedIcon: const Icon(Icons.favorite),
      onPressed: () async {
        final messenger = ScaffoldMessenger.of(context);
        if (!signedIn) {
          messenger.showSnackBar(
            SnackBar(
              content: Text(l10n.savedSignInMessage),
              action: SnackBarAction(
                label: l10n.signInButton,
                onPressed: () => ref.read(authControllerProvider.notifier).signIn(),
              ),
            ),
          );
          return;
        }

        try {
          await ref.read(savedIdsProvider.notifier).toggle(listingId);
          await HapticFeedback.selectionClick();
        } on Exception catch (e) {
          messenger.showSnackBar(SnackBar(content: Text(savedError(l10n, e))));
        }
      },
    );
  }
}

/// "Save search" from the results: a name and how often to be alerted.
Future<void> showSaveSearchDialog(BuildContext context, WidgetRef ref, SearchFilter filter) async {
  final l10n = AppLocalizations.of(context);
  final messenger = ScaffoldMessenger.of(context);
  if (!ref.read(authControllerProvider).signedIn) {
    messenger.showSnackBar(
      SnackBar(
        content: Text(l10n.savedSearchSignInMessage),
        action: SnackBarAction(
          label: l10n.signInButton,
          onPressed: () => ref.read(authControllerProvider.notifier).signIn(),
        ),
      ),
    );
    return;
  }

  final result = await showDialog<(String, AlertFrequency)>(
    context: context,
    builder: (_) => const _SaveSearchDialog(),
  );
  if (result == null) {
    return;
  }

  try {
    await ref.read(savedSearchesProvider.notifier).add(result.$1, filter, result.$2);
    messenger.showSnackBar(SnackBar(content: Text(l10n.savedSearchSaved)));
  } on Exception catch (e) {
    messenger.showSnackBar(SnackBar(content: Text(savedError(l10n, e))));
  }
}

class _SaveSearchDialog extends StatefulWidget {
  const _SaveSearchDialog();

  @override
  State<_SaveSearchDialog> createState() => _SaveSearchDialogState();
}

class _SaveSearchDialogState extends State<_SaveSearchDialog> {
  final _name = TextEditingController();
  AlertFrequency _frequency = AlertFrequency.instant;

  @override
  void dispose() {
    _name.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final name = _name.text.trim();
    return AlertDialog(
      title: Text(l10n.savedSearchDialogTitle),
      content: Column(
        mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.start,
        spacing: Space.m,
        children: [
          TextField(
            controller: _name,
            autofocus: true,
            maxLength: SavedLimits.maxNameLength,
            decoration: InputDecoration(label: FitText(l10n.savedSearchNameLabel), hintText: l10n.savedSearchNameHint),
            onChanged: (_) => setState(() {}),
          ),
          Text(l10n.savedSearchAlertLabel, style: Theme.of(context).textTheme.titleSmall),
          SegmentedButton<AlertFrequency>(
            segments: [
              ButtonSegment(value: AlertFrequency.instant, label: Text(l10n.alertFrequencyInstant)),
              ButtonSegment(value: AlertFrequency.daily, label: Text(l10n.alertFrequencyDaily)),
            ],
            selected: {_frequency},
            onSelectionChanged: (s) => setState(() => _frequency = s.first),
          ),
          Text(l10n.savedSearchAlertHint, style: Theme.of(context).textTheme.bodySmall),
        ],
      ),
      actions: [
        TextButton(onPressed: () => Navigator.of(context).pop(), child: Text(l10n.dialogCancel)),
        FilledButton(
          onPressed: name.isEmpty ? null : () => Navigator.of(context).pop((name, _frequency)),
          child: Text(l10n.savedSearchSave),
        ),
      ],
    );
  }
}

String savedError(AppLocalizations l10n, Object error) => switch (error) {
  ApiException(code: 'search.saved_listings_limit') => l10n.savedRoomsLimit,
  ApiException(code: 'search.saved_searches_limit') => l10n.savedSearchesLimit,
  ApiException(code: 'search.listing_not_found') => l10n.detailGoneMessage,
  ApiException(failure: ApiFailure.offline || ApiFailure.timeout) => l10n.errorOfflineMessage,
  ApiException(failure: ApiFailure.unauthorized) => l10n.sessionEnded,
  ApiException(failure: ApiFailure.rateLimited) => l10n.errorRateLimitedMessage,
  _ => l10n.errorServerMessage,
};
