import 'package:flutter/foundation.dart' show kReleaseMode;

/// Route paths, shared by features without importing the router itself.
/// Deep links to listings come with Phase 17; until then these are reached only from inside the app.
abstract final class AppRoutes {
  static const search = '/search';
  static const saved = '/saved';
  static const post = '/post';
  static const messages = '/messages';
  static const account = '/account';
  static const gallery = '/account/gallery';

  /// Advertiser onboarding (Phase 12), inside the Account tab.
  static const advertiser = '/account/advertiser';
  static const advertiserType = '$advertiser/type';
  static const advertiserDeclarations = '$advertiser/declarations';
  static const advertiserAddContact = '$advertiser/contacts/new';
  static String advertiserVerifyContact(String id) => '$advertiser/contacts/$id/verify';

  /// The ad wizard (Phase 13), inside the Post tab.
  static String draft(String id) => '$post/drafts/$id';
  static const published = '$post/published';

  /// My ads (Phase 14), inside the Post tab.
  static const myAds = '$post/ads';
  static String myAd(String id) => '$myAds/$id';
  static String editAd(String id) => '$myAds/$id/edit';

  /// Full-screen pickers above the tabs.
  static const stationPicker = '/stations';
  static const searchFilters = '/filters';

  /// A listing opened from the results, inside the Search tab.
  static String listing(String id) => '$search/listing/$id';

  /// The design-system gallery is a review tool: debug and profile builds only.
  static const galleryAvailable = !kReleaseMode;
}
