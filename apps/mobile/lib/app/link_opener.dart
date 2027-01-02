import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../core/routing/app_links.dart';
import '../core/routing/app_routes.dart';
import '../core/routing/link_source.dart';
import '../core/share/share_links.dart';
import 'router.dart';

/// Shows the room of a website link that the phone opened with the app. Any other link leaves the app where it is and is
/// never shown or logged (T-39).
final linkOpenerProvider = Provider<void>((ref) {
  final router = ref.watch(routerProvider);
  final website = ref.watch(shareLinksProvider).webBaseUrl;
  final links = ref.watch(openedLinksProvider).listen((link) {
    if (AppLinks.listingId(link, website) case final id?) {
      router.go(AppRoutes.listing(id));
    }
  });
  ref.onDispose(links.cancel);
});
