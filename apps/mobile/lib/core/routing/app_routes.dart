import 'package:flutter/foundation.dart' show kReleaseMode;

/// Route paths, shared by features without importing the router itself.
/// Deep links to listings come with Phase 17.
abstract final class AppRoutes {
  static const search = '/search';
  static const saved = '/saved';
  static const post = '/post';
  static const messages = '/messages';
  static const account = '/account';
  static const gallery = '/account/gallery';

  /// The design-system gallery is a review tool: debug and profile builds only.
  static const galleryAvailable = !kReleaseMode;
}
