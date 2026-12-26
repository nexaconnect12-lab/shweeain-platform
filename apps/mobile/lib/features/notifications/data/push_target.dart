import '../../../core/routing/app_routes.dart';

final _uuid = RegExp(r'^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$');

/// The screen a tapped push opens (the data is made by PushTemplates.Data on the server). Anything unknown or
/// malformed opens the inbox, never a path taken from the push.
String pushTarget(Map<String, Object?> data) {
  String? id(String key) => switch (data[key]) {
    final String value when _uuid.hasMatch(value) => value,
    _ => null,
  };
  final listing = id('listingId');
  return switch (data['kind']) {
    'message_received' => switch (id('conversationId')) {
      final conversation? => AppRoutes.conversation(conversation),
      null => AppRoutes.messages,
    },
    'saved_search_match' when listing != null => AppRoutes.listing(listing),
    'wanted_match' when listing != null => AppRoutes.matchingRequests(listing),
    'expiry_reminder' when listing != null => AppRoutes.myAd(listing),
    _ => AppRoutes.inbox,
  };
}

/// The inbox item of a push, to mark it read; null for messages, which are not in the inbox.
String? pushInboxItem(Map<String, Object?> data) => switch (data['notificationId']) {
  final String id when data['kind'] != 'message_received' && _uuid.hasMatch(id) => id,
  _ => null,
};
