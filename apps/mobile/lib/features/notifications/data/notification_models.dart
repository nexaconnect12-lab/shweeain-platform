import 'package:flutter/foundation.dart';

enum NotificationKind {
  savedSearchMatch('saved_search_match'),
  wantedMatch('wanted_match'),
  expiryReminder('expiry_reminder'),

  /// A moderator rejected or removed one of the reader's listings or room requests (Phase 20).
  moderationNotice('moderation_notice');

  const NotificationKind(this.apiValue);

  final String apiValue;

  static NotificationKind? fromApi(Object? value) => values.where((k) => k.apiValue == value).firstOrNull;
}

/// An inbox item (FR-NTF-01). Texts are made by the app in the reader's language from these IDs and names.
@immutable
class InboxItem {
  const InboxItem({
    required this.id,
    required this.kind,
    required this.createdAt,
    required this.read,
    this.listingId,
    this.requestId,
    this.savedSearchName,
    this.titleEn,
    this.titleMy,
    this.subjectKind,
    this.decision,
    this.reason,
    this.step,
  });

  final String id;
  final NotificationKind kind;
  final DateTime createdAt;
  final bool read;
  final String? listingId;
  final String? requestId;
  final String? savedSearchName;
  final String? titleEn;
  final String? titleMy;

  /// Moderation notices: 'listing' or 'wanted_request', 'rejected' or 'removed', and the reason code.
  final String? subjectKind;
  final String? decision;
  final String? reason;

  /// Reminders about an ad: `ask` (is the room still available?), `paused` (not answered), or null (it expires soon).
  final String? step;

  String? title(String language) => language == 'my' ? (titleMy ?? titleEn) : (titleEn ?? titleMy);

  InboxItem markedRead() => InboxItem(
    id: id,
    kind: kind,
    createdAt: createdAt,
    read: true,
    listingId: listingId,
    requestId: requestId,
    savedSearchName: savedSearchName,
    titleEn: titleEn,
    titleMy: titleMy,
    subjectKind: subjectKind,
    decision: decision,
    reason: reason,
    step: step,
  );

  /// Null for a kind this app does not know (a newer server) or a malformed item: it is left out.
  static InboxItem? fromJson(Object? json) {
    if (json is! Map) {
      return null;
    }

    final id = json['id'];
    final kind = NotificationKind.fromApi(json['kind']);
    final created = DateTime.tryParse('${json['createdAt']}');
    final data = json['data'];
    if (id is! String || kind == null || created == null || data is! Map) {
      return null;
    }

    String? text(String key) => data[key] is String ? data[key] as String : null;
    String? uuid(String key) {
      final value = text(key);
      return value != null && _uuid.hasMatch(value) ? value : null;
    }

    return InboxItem(
      id: id,
      kind: kind,
      createdAt: created,
      read: json['readAt'] != null,
      listingId: uuid('listingId'),
      requestId: uuid('requestId'),
      savedSearchName: text('savedSearchName'),
      titleEn: text('titleEn'),
      titleMy: text('titleMy'),
      subjectKind: text('subjectKind'),
      decision: text('decision'),
      reason: text('reason'),
      step: text('step'),
    );
  }

  static final _uuid = RegExp(r'^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$');
}

@immutable
class InboxPage {
  const InboxPage({required this.items, required this.nextCursor, required this.unreadCount});

  final List<InboxItem> items;
  final String? nextCursor;
  final int unreadCount;
}

@immutable
class NotificationPreferences {
  const NotificationPreferences({
    required this.pushEnabled,
    required this.savedSearchAlerts,
    required this.wantedAlerts,
    required this.expiryReminders,
    this.messages = true,
    this.messageText = true,
  });

  final bool pushEnabled;
  final bool savedSearchAlerts;
  final bool wantedAlerts;
  final bool expiryReminders;

  /// Pushes for new messages (Phase 17). These never go to the inbox and are not counted in the daily push limit.
  final bool messages;

  /// Those pushes show the beginning of the message.
  final bool messageText;

  static NotificationPreferences fromJson(Map<String, Object?> json) => NotificationPreferences(
    pushEnabled: json['pushEnabled']! as bool,
    savedSearchAlerts: json['savedSearchAlerts']! as bool,
    wantedAlerts: json['wantedAlerts']! as bool,
    expiryReminders: json['expiryReminders']! as bool,
    messages: json['messages'] as bool? ?? true,
    messageText: json['messageText'] as bool? ?? true,
  );
}
