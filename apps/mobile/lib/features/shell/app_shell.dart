import 'dart:async';
import 'dart:math' as math;

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/auth/auth_controller.dart';
import '../../core/widgets/page_scaffold.dart';
import '../../l10n/generated/app_localizations.dart';
import '../messages/ui/conversations_page.dart';
import '../notifications/state/notification_state.dart';
import '../search/state/recent_searches.dart';

/// The five-tab frame of the app. Each tab keeps its own navigation stack.
class AppShell extends ConsumerWidget {
  const AppShell({super.key, required this.navigationShell});

  final StatefulNavigationShell navigationShell;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    // Registers this install for pushes while signed in, and drops it after a sign-out (K-122).
    ref.watch(deviceRegistrationProvider);
    // Here and not in the searches themselves: what only a hidden tab listens to is paused.
    ref.listen(authControllerProvider.select((auth) => auth.signedIn), (was, isNow) {
      if ((was ?? false) && !isNow) {
        unawaited(ref.read(recentSearchesProvider.notifier).clear());
      }
    });

    return Scaffold(
      body: navigationShell,
      bottomNavigationBar: _WholeTabNames(
        names: [l10n.tabSearch, l10n.tabSaved, l10n.tabPost, l10n.tabMessages, l10n.tabAccount],
        child: FullWidthTabs(
          child: NavigationBar(
            selectedIndex: navigationShell.currentIndex,
            // A second tap on the current tab returns to its first screen.
            onDestinationSelected: (index) =>
                navigationShell.goBranch(index, initialLocation: index == navigationShell.currentIndex),
            destinations: [
              NavigationDestination(
                icon: const Icon(Icons.search_outlined),
                selectedIcon: const Icon(Icons.search),
                label: l10n.tabSearch,
              ),
              NavigationDestination(
                icon: const Icon(Icons.favorite_border),
                selectedIcon: const Icon(Icons.favorite),
                label: l10n.tabSaved,
              ),
              NavigationDestination(
                icon: const Icon(Icons.add_circle_outline),
                selectedIcon: const Icon(Icons.add_circle),
                label: l10n.tabPost,
              ),
              NavigationDestination(
                icon: const MessagesTabIcon(selected: false),
                selectedIcon: const MessagesTabIcon(selected: true),
                label: l10n.tabMessages,
              ),
              NavigationDestination(
                icon: const Icon(Icons.person_outline),
                selectedIcon: const Icon(Icons.person),
                label: l10n.tabAccount,
              ),
            ],
          ),
        ),
      ),
    );
  }
}

/// Makes the text of the bar just small enough that no word of a tab's name breaks apart (large text, small phone).
class _WholeTabNames extends StatelessWidget {
  const _WholeTabNames({required this.names, required this.child});

  final List<String> names;
  final Widget child;

  @override
  Widget build(BuildContext context) {
    final scaler = MediaQuery.textScalerOf(context);
    final style = Theme.of(context).textTheme.labelMedium!;
    var widest = 0.0;
    for (final word in names.expand((name) => name.split(' '))) {
      final painter = TextPainter(
        text: TextSpan(text: word, style: style),
        textDirection: Directionality.of(context),
        locale: Localizations.localeOf(context),
      )..layout();
      widest = math.max(widest, painter.width);
      painter.dispose();
    }

    // A hair less than the room of one tab, so that rounding does not break the word.
    final fits = (MediaQuery.sizeOf(context).width / names.length - 1) / widest;
    return MediaQuery(
      data: MediaQuery.of(context).copyWith(textScaler: scaler.clamp(maxScaleFactor: math.max(1, fits))),
      child: child,
    );
  }
}
