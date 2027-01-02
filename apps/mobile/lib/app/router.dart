import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../core/routing/app_routes.dart';
import '../core/widgets/reload_when_shown.dart';
import '../features/account/account_data_page.dart';
import '../features/account/account_page.dart';
import '../features/account/blocked_people_page.dart';
import '../features/account/terms_page.dart';
import '../features/advertiser/ui/advertiser_page.dart';
import '../features/advertiser/ui/advertiser_type_page.dart';
import '../features/advertiser/ui/contact_pages.dart';
import '../features/advertiser/ui/declarations_page.dart';
import '../features/appeals/data/appeal_repository.dart';
import '../features/gallery/gallery_page.dart';
import '../features/messages/data/messaging_models.dart';
import '../features/messages/ui/conversations_page.dart';
import '../features/messages/ui/starred_page.dart';
import '../features/messages/ui/thread_page.dart';
import '../features/my_ads/state/my_ads_state.dart';
import '../features/my_ads/ui/my_ads_page.dart';
import '../features/notifications/ui/inbox_page.dart';
import '../features/post/data/post_models.dart';
import '../features/saved/ui/saved_page.dart';
import '../features/post/state/post_state.dart';
import '../features/post/ui/post_page.dart';
import '../features/post/ui/wizard_page.dart';
import '../features/search/data/search_models.dart';
import '../features/search/ui/filters_page.dart';
import '../features/search/ui/home_page.dart';
import '../features/search/ui/listing_detail_page.dart';
import '../features/search/ui/place_map.dart';
import '../features/search/ui/place_page.dart';
import '../features/search/ui/results_map_page.dart';
import '../features/search/ui/search_page.dart';
import '../features/shell/app_shell.dart';
import '../features/shell/not_found_page.dart';
import '../features/wanted/state/wanted_state.dart';
import '../features/wanted/ui/my_wanted_page.dart';
import '../features/wanted/ui/wanted_browse_page.dart';
import '../features/wanted/ui/wanted_form_page.dart';

final _uuid = RegExp(r'^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$');

/// Where the app opens; tests of other pages start there directly.
final startLocationProvider = Provider<String>((_) => AppRoutes.search);

final routerProvider = Provider<GoRouter>((ref) {
  final router = GoRouter(
    initialLocation: ref.watch(startLocationProvider),
    // Unknown locations never show or log the link itself (T-39).
    errorBuilder: (_, _) => const NotFoundPage(),
    redirect: (_, state) => state.uri.path == '/' ? AppRoutes.search : null,
    routes: [
      GoRoute(
        path: AppRoutes.terms,
        pageBuilder: (_, state) => MaterialPage(key: state.pageKey, fullscreenDialog: true, child: const TermsPage()),
      ),
      GoRoute(
        path: AppRoutes.place,
        pageBuilder: (_, state) => MaterialPage(
          key: state.pageKey,
          fullscreenDialog: true,
          child: PlacePage(fresh: state.uri.queryParameters['new'] == '1'),
        ),
      ),
      GoRoute(
        path: AppRoutes.searchFilters,
        pageBuilder: (_, state) => MaterialPage(key: state.pageKey, fullscreenDialog: true, child: const FiltersPage()),
      ),
      GoRoute(
        path: '/compose/:kind/:id',
        builder: (_, state) {
          final kind = SubjectKind.parse(state.pathParameters['kind']);
          final id = state.pathParameters['id'] ?? '';
          final title = state.extra is String ? state.extra! as String : null;
          return kind != null && _uuid.hasMatch(id)
              ? NewConversationPage(kind: kind, subjectId: id, title: title)
              : const NotFoundPage();
        },
      ),
      StatefulShellRoute.indexedStack(
        builder: (context, state, shell) => AppShell(navigationShell: shell),
        branches: [
          StatefulShellBranch(
            routes: [
              GoRoute(
                path: AppRoutes.search,
                builder: (_, _) => const HomePage(),
                routes: [
                  GoRoute(path: 'results', builder: (_, _) => const SearchPage()),
                  GoRoute(path: 'map', builder: (_, _) => const ResultsMapPage()),
                  GoRoute(
                    path: 'listing/:id',
                    builder: (_, state) => _uuid.hasMatch(state.pathParameters['id'] ?? '')
                        ? ListingDetailPage(
                            id: state.pathParameters['id']!,
                            // What the results already showed of it, so that the page opens at once.
                            item: state.extra is SearchResultItem ? state.extra! as SearchResultItem : null,
                          )
                        : const NotFoundPage(),
                    routes: [
                      GoRoute(
                        path: 'map',
                        builder: (_, state) => _uuid.hasMatch(state.pathParameters['id'] ?? '')
                            ? PlaceMapPage(
                                id: state.pathParameters['id']!,
                                room: state.extra is SearchResultItem ? state.extra! as SearchResultItem : null,
                              )
                            : const NotFoundPage(),
                      ),
                    ],
                  ),
                  GoRoute(path: 'notifications', builder: (_, _) => const InboxPage()),
                  GoRoute(
                    path: 'requests',
                    builder: (_, _) => const WantedBrowsePage(),
                    routes: [
                      GoRoute(
                        path: ':id',
                        builder: (_, state) {
                          final id = state.pathParameters['id'] ?? '';
                          return _uuid.hasMatch(id) ? WantedDetailPage(id: id) : const NotFoundPage();
                        },
                      ),
                    ],
                  ),
                ],
              ),
            ],
          ),
          StatefulShellBranch(
            routes: [GoRoute(path: AppRoutes.saved, builder: (_, _) => const SavedPage())],
          ),
          StatefulShellBranch(
            routes: [
              GoRoute(
                path: AppRoutes.post,
                builder: (_, _) => ReloadWhenShown(providers: [draftListProvider], child: const PostPage()),
                routes: [
                  GoRoute(
                    path: 'drafts/:id',
                    builder: (_, state) {
                      final id = state.pathParameters['id'] ?? '';
                      return _uuid.hasMatch(id) ? WizardPage(draftId: id) : const NotFoundPage();
                    },
                  ),
                  GoRoute(
                    path: 'published',
                    builder: (_, state) =>
                        PublishedPage(result: state.extra is PublishResult ? state.extra! as PublishResult : null),
                  ),
                  GoRoute(
                    path: 'requests',
                    builder: (_, _) => ReloadWhenShown(providers: [myWantedProvider], child: const MyWantedPage()),
                    routes: [
                      GoRoute(path: 'new', builder: (_, _) => const WantedFormPage()),
                      GoRoute(
                        path: ':id',
                        builder: (_, state) {
                          final id = state.pathParameters['id'] ?? '';
                          return _uuid.hasMatch(id)
                              ? ReloadWhenShown(
                                  providers: [
                                    myWantedAdProvider(id),
                                    appealProvider((AppealSubject.wantedRequest, id)),
                                  ],
                                  child: MyWantedAdPage(id: id),
                                )
                              : const NotFoundPage();
                        },
                        routes: [
                          GoRoute(
                            path: 'edit',
                            builder: (_, state) {
                              final id = state.pathParameters['id'] ?? '';
                              return _uuid.hasMatch(id) ? WantedFormPage.edit(id: id) : const NotFoundPage();
                            },
                          ),
                        ],
                      ),
                    ],
                  ),
                  GoRoute(
                    path: 'ads',
                    builder: (_, _) => ReloadWhenShown(providers: [myAdsProvider], child: const MyAdsPage()),
                    routes: [
                      GoRoute(
                        path: ':id',
                        builder: (_, state) {
                          final id = state.pathParameters['id'] ?? '';
                          return _uuid.hasMatch(id)
                              ? ReloadWhenShown(
                                  providers: [
                                    myAdProvider(id),
                                    myAdStatsProvider(id),
                                    myAdHistoryProvider(id),
                                    appealProvider((AppealSubject.listing, id)),
                                  ],
                                  child: MyAdPage(id: id),
                                )
                              : const NotFoundPage();
                        },
                        routes: [
                          GoRoute(
                            path: 'requests',
                            builder: (_, state) {
                              final id = state.pathParameters['id'] ?? '';
                              return _uuid.hasMatch(id) ? MatchingRequestsPage(listingId: id) : const NotFoundPage();
                            },
                          ),
                          GoRoute(
                            path: 'edit',
                            builder: (_, state) {
                              final id = state.pathParameters['id'] ?? '';
                              return _uuid.hasMatch(id) ? WizardPage.edit(listingId: id) : const NotFoundPage();
                            },
                          ),
                        ],
                      ),
                    ],
                  ),
                ],
              ),
            ],
          ),
          StatefulShellBranch(
            routes: [
              GoRoute(
                path: AppRoutes.messages,
                builder: (_, _) => const ConversationsPage(),
                routes: [
                  GoRoute(path: 'starred', builder: (_, _) => const StarredMessagesPage()),
                  GoRoute(
                    path: ':id',
                    builder: (_, state) {
                      final id = state.pathParameters['id'] ?? '';
                      final at = int.tryParse(state.uri.queryParameters['at'] ?? '');
                      return _uuid.hasMatch(id) ? ThreadPage(id: id, at: at) : const NotFoundPage();
                    },
                  ),
                ],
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
                  GoRoute(path: 'notifications', builder: (_, _) => const NotificationSettingsPage()),
                  GoRoute(path: 'blocked', builder: (_, _) => const BlockedPeoplePage()),
                  GoRoute(path: 'data', builder: (_, _) => const AccountDataPage()),
                  GoRoute(
                    path: 'advertiser',
                    builder: (_, _) => const AdvertiserPage(),
                    routes: [
                      GoRoute(path: 'type', builder: (_, _) => const ChangeAdvertiserTypePage()),
                      GoRoute(path: 'declarations', builder: (_, _) => const DeclarationsPage()),
                      GoRoute(path: 'contacts/new', builder: (_, _) => const AddContactPage()),
                      GoRoute(
                        path: 'contacts/:id/verify',
                        builder: (_, state) {
                          final id = state.pathParameters['id'] ?? '';
                          return _uuid.hasMatch(id) ? VerifyContactPage(contactId: id) : const NotFoundPage();
                        },
                      ),
                    ],
                  ),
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
