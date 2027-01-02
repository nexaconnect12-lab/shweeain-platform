import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api/api_error_view.dart';
import '../../../core/design/tokens.dart';
import '../../../core/routing/app_routes.dart';
import '../../../core/format/formatters.dart';
import '../../../core/widgets/page_scaffold.dart';
import '../../../core/widgets/fit_text.dart';
import '../../../core/widgets/loading.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../notifications/ui/inbox_page.dart';
import '../../update/update_views.dart';
import '../data/search_filter.dart';
import '../state/recent_searches.dart';
import '../state/search_state.dart';
import 'home_banner.dart';
import 'search_page.dart';
import 'search_widgets.dart';

/// The first page of the app: one search bar, the last searches and the newest rooms.
class HomePage extends ConsumerStatefulWidget {
  const HomePage({super.key});

  static const recentShown = 3;
  static const newestShown = 5;

  @override
  ConsumerState<HomePage> createState() => _HomePageState();
}

class _HomePageState extends ConsumerState<HomePage> {
  /// The page also lies under results and rooms opened from elsewhere: it asks for nothing until it is first seen.
  bool _seen = false;

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    _seen = _seen || (ModalRoute.of(context)?.isCurrent ?? true);
  }

  @override
  Widget build(BuildContext context) {
    if (!_seen) {
      return const Scaffold();
    }

    final l10n = AppLocalizations.of(context);
    final colours = Theme.of(context).colorScheme;
    final recent = ref.watch(recentSearchesProvider).value ?? const [];
    final List<Widget> newest = switch (ref.watch(newestRoomsProvider)) {
      AsyncData(:final value) when value.items.isEmpty => [
        Padding(
          padding: const EdgeInsets.symmetric(horizontal: Space.l, vertical: Space.s),
          child: Text(l10n.homeEmpty),
        ),
      ],
      AsyncData(:final value) => [
        if (value.keptAt case final at?) _KeptNotice(at: at),
        for (final item in value.items.take(HomePage.newestShown))
          Padding(
            padding: const EdgeInsets.fromLTRB(Space.l, Space.xs, Space.l, Space.s),
            child: ResultCard(item: item),
          ),
        if (value.keptAt == null)
          Padding(
            padding: const EdgeInsets.fromLTRB(Space.l, Space.s, Space.l, Space.xl),
            child: OutlinedButton(
              onPressed: () => openResults(context, ref, const SearchFilter(sort: 'latest')),
              child: Text(l10n.homeSeeAll),
            ),
          ),
      ],
      AsyncError(:final error, isLoading: false) => [
        ApiErrorView(error: error, onRetry: () => ref.invalidate(newestRoomsProvider)),
      ],
      _ => [const Padding(padding: EdgeInsets.all(Space.xxl), child: Loading())],
    };

    return Scaffold(
      appBar: AppBar(
        backgroundColor: HomeBanner.sky(colours),
        foregroundColor: colours.onPrimaryContainer,
        actionsIconTheme: IconThemeData(color: colours.onPrimaryContainer),
        scrolledUnderElevation: 0,
        title: FitText(l10n.searchTitle),
        actions: [
          const InboxBell(),
          IconButton(
            onPressed: () => context.push(AppRoutes.wanted),
            tooltip: l10n.wantedBrowseTitle,
            icon: const Icon(Icons.person_search_outlined),
          ),
        ],
      ),
      body: RefreshIndicator(
        onRefresh: () => ref.refresh(newestRoomsProvider.future).then((_) {}, onError: (_) {}),
        child: ListView(
          physics: const AlwaysScrollableScrollPhysics(),
          children: [
            // The picture reaches the edge of the screen, everything else stays clear of its sides.
            const HomeBanner(child: SideSpace(child: PlaceSearchBar(fresh: true))),
            for (final part in [
              const UpdateNotice(),
              if (recent.isNotEmpty) ...[
                const RecentHeading(),
                for (final filter in recent.take(HomePage.recentShown)) SearchTile(filter: filter),
              ],
              PageHeading(l10n.homeNewestTitle),
              ...newest,
            ])
              SideSpace(child: part),
          ],
        ),
      ),
    );
  }
}

/// Says that the rooms below are from an earlier time.
class _KeptNotice extends ConsumerWidget {
  const _KeptNotice({required this.at});

  final DateTime at;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final locale = Localizations.localeOf(context).toLanguageTag();
    final local = at.toLocal();
    return Padding(
      padding: const EdgeInsets.fromLTRB(Space.l, Space.xs, Space.l, Space.s),
      child: Card(
        margin: EdgeInsets.zero,
        child: Padding(
          padding: const EdgeInsets.all(Space.m),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            spacing: Space.s,
            children: [
              Row(
                spacing: Space.m,
                children: [
                  const Icon(Icons.wifi_off),
                  Expanded(
                    child: Text(l10n.homeKept('${Formatters.date(local, locale)}, ${Formatters.time(local, locale)}')),
                  ),
                ],
              ),
              FilledButton.tonal(onPressed: () => ref.invalidate(newestRoomsProvider), child: Text(l10n.tryAgain)),
            ],
          ),
        ),
      ),
    );
  }
}
