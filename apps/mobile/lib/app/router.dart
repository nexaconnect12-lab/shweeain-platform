import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../core/routing/app_routes.dart';
import '../features/account/account_page.dart';
import '../features/gallery/gallery_page.dart';
import '../features/search/data/search_models.dart';
import '../features/search/ui/filters_page.dart';
import '../features/search/ui/listing_detail_page.dart';
import '../features/search/ui/search_page.dart';
import '../features/search/ui/station_picker_page.dart';
import '../features/shell/app_shell.dart';
import '../features/shell/coming_soon_page.dart';
import '../features/shell/not_found_page.dart';
import '../l10n/generated/app_localizations.dart';

final routerProvider = Provider<GoRouter>((ref) {
  ComingSoonPage page(String Function(AppLocalizations l10n) title, IconData icon) =>
      ComingSoonPage(title: title, icon: icon);

  final router = GoRouter(
    initialLocation: AppRoutes.search,
    // Unknown locations never show or log the link itself (T-39).
    errorBuilder: (_, _) => const NotFoundPage(),
    redirect: (_, state) => state.uri.path == '/' ? AppRoutes.search : null,
    routes: [
      GoRoute(
        path: AppRoutes.stationPicker,
        pageBuilder: (_, state) =>
            MaterialPage(key: state.pageKey, fullscreenDialog: true, child: const StationPickerPage()),
      ),
      GoRoute(
        path: AppRoutes.searchFilters,
        pageBuilder: (_, state) => MaterialPage(key: state.pageKey, fullscreenDialog: true, child: const FiltersPage()),
      ),
      StatefulShellRoute.indexedStack(
        builder: (context, state, shell) => AppShell(navigationShell: shell),
        branches: [
          StatefulShellBranch(
            routes: [
              GoRoute(
                path: AppRoutes.search,
                builder: (_, _) => const SearchPage(),
                routes: [
                  GoRoute(
                    path: 'listing/:id',
                    builder: (_, state) => ListingDetailPage(
                      id: state.pathParameters['id']!,
                      // The nearest station is known only from the results; the detail API does not send it.
                      station: state.extra is NearestStation ? state.extra! as NearestStation : null,
                    ),
                  ),
                ],
              ),
            ],
          ),
          StatefulShellBranch(
            routes: [
              GoRoute(path: AppRoutes.saved, builder: (_, _) => page((l10n) => l10n.savedTitle, Icons.favorite_border)),
            ],
          ),
          StatefulShellBranch(
            routes: [
              GoRoute(path: AppRoutes.post, builder: (_, _) => page((l10n) => l10n.postTitle, Icons.add_home_outlined)),
            ],
          ),
          StatefulShellBranch(
            routes: [
              GoRoute(
                path: AppRoutes.messages,
                builder: (_, _) => page((l10n) => l10n.messagesTitle, Icons.chat_bubble_outline),
              ),
            ],
          ),
          StatefulShellBranch(
            routes: [
              GoRoute(
                path: AppRoutes.account,
                builder: (_, _) => const AccountPage(),
                routes: [
                  if (AppRoutes.galleryAvailable) GoRoute(path: 'gallery', builder: (_, _) => const GalleryPage()),
                ],
              ),
            ],
          ),
        ],
      ),
    ],
  );
  ref.onDispose(router.dispose);
  return router;
});
