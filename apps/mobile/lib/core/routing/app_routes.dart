import 'package:flutter/foundation.dart' show kReleaseMode;

/// Route paths, shared by features without importing the router itself.
/// They are reached only from inside the app: a website link opens a listing and nothing else (app_links.dart, T-39).
abstract final class AppRoutes {
  /// The home page of the Search tab, with the results inside it.
  static const search = '/search';
  static const results = '$search/results';
  static const resultsMap = '$search/map';
  static const saved = '/saved';
  static const post = '/post';
  static const messages = '/messages';
  static const account = '/account';

  /// A conversation (Phase 17), inside the Messages tab.
  /// [at] is the position of a message to scroll to.
  static String conversation(String id, {int? at}) => at == null ? '$messages/$id' : '$messages/$id?at=$at';

  static const starred = '$messages/starred';

  /// The first message about a listing or room request (`listing` or `wanted_request`), above the tabs.
  static String newMessage(String kind, String subjectId) => '/compose/$kind/$subjectId';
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

  /// Room Wanted and roommate ads (Phase 15): browsing inside the Search tab, one's own inside the Post tab.
  static const wanted = '$search/requests';
  static String wantedAd(String id) => '$wanted/$id';
  static const myWanted = '$post/requests';
  static const newWanted = '$myWanted/new';
  static String myWantedAd(String id) => '$myWanted/$id';
  static String editWanted(String id) => '$myWanted/$id/edit';
  static String matchingRequests(String listingId) => '$myAds/$listingId/requests';

  /// The inbox (Phase 16), inside the Search tab, and its settings inside the Account tab.
  static const inbox = '$search/notifications';
  static const notificationSettings = '$account/notifications';

  /// Whom the user blocked, inside the Account tab.
  static const blockedPeople = '$account/blocked';

  /// Data export and account deletion, inside the Account tab.
  static const accountData = '$account/data';

  /// Shown when the server asks for the terms of use.
  static const terms = '/terms';

  /// Full-screen pickers above the tabs.
  static const place = '/place';

  /// [place] without the present search.
  static const newPlace = '$place?new=1';
  static const searchFilters = '/filters';

  /// A listing opened from the results, inside the Search tab.
  static String listing(String id) => '$search/listing/$id';
  static String listingMap(String id) => '${listing(id)}/map';

  /// The design-system gallery is a review tool: debug and profile builds only.
  static const galleryAvailable = !kReleaseMode;
}
