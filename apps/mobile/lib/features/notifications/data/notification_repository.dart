import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/api/api_client.dart';
import 'notification_models.dart';

/// The inbox, push preferences and push devices (Core.Api `/notifications/v1`, Phase 16). Signed-in users only.
abstract interface class NotificationRepository {
  Future<InboxPage> inbox({String? cursor});

  Future<int> unreadCount();

  Future<void> markRead(String id);

  Future<void> markAllRead();

  Future<NotificationPreferences> preferences();

  Future<NotificationPreferences> changePreferences({
    bool? pushEnabled,
    bool? savedSearchAlerts,
    bool? wantedAlerts,
    bool? expiryReminders,
    bool? messages,
    bool? messageText,
  });

  Future<void> registerDevice({required String token, required String platform, required String language});

  Future<void> unregisterDevice(String token);
}

class HttpNotificationRepository implements NotificationRepository {
  HttpNotificationRepository(this._api);

  final ApiClient _api;

  static const _base = '/notifications/v1';

  @override
  Future<InboxPage> inbox({String? cursor}) async {
    final json = await _api.getJson('$_base/inbox', query: {'cursor': ?cursor}, authenticated: true);
    return _parse(
      () => InboxPage(
        items: [for (final item in json['items']! as List) ?InboxItem.fromJson(item)],
        nextCursor: json['nextCursor'] as String?,
        unreadCount: json['unreadCount']! as int,
      ),
    );
  }

  @override
  Future<int> unreadCount() async {
    final json = await _api.getJson('$_base/inbox/unread-count', authenticated: true);
    return _parse(() => json['count']! as int);
  }

  @override
  Future<void> markRead(String id) => _api.postJson('$_base/inbox/${_id(id)}/read', null, authenticated: true);

  @override
  Future<void> markAllRead() => _api.postJson('$_base/inbox/read-all', null, authenticated: true);

  @override
  Future<NotificationPreferences> preferences() async {
    final json = await _api.getJson('$_base/preferences', authenticated: true);
    return _parse(() => NotificationPreferences.fromJson(json));
  }

  @override
  Future<NotificationPreferences> changePreferences({
    bool? pushEnabled,
    bool? savedSearchAlerts,
    bool? wantedAlerts,
    bool? expiryReminders,
    bool? messages,
    bool? messageText,
  }) async {
    final json = await _api.putJson('$_base/preferences', {
      'pushEnabled': ?pushEnabled,
      'savedSearchAlerts': ?savedSearchAlerts,
      'wantedAlerts': ?wantedAlerts,
      'expiryReminders': ?expiryReminders,
      'messages': ?messages,
      'messageText': ?messageText,
    }, authenticated: true);
    return _parse(() => NotificationPreferences.fromJson(json));
  }

  @override
  Future<void> registerDevice({required String token, required String platform, required String language}) =>
      _api.putJson('$_base/devices', {'token': token, 'platform': platform, 'language': language}, authenticated: true);

  @override
  Future<void> unregisterDevice(String token) =>
      _api.postJson('$_base/devices/unregister', {'token': token}, authenticated: true);

  static final _uuid = RegExp(r'^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$');

  static String _id(String id) => _uuid.hasMatch(id) ? id : throw const ApiException(ApiFailure.invalid);

  static T _parse<T>(T Function() parse) {
    try {
      return parse();
    } on FormatException {
      throw const ApiException(ApiFailure.server);
    } on TypeError {
      throw const ApiException(ApiFailure.server);
    }
  }
}

final notificationRepositoryProvider = Provider<NotificationRepository>(
  (ref) => HttpNotificationRepository(ref.watch(apiClientProvider)),
);
