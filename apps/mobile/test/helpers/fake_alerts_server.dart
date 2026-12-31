import 'dart:convert';

import 'package:http/http.dart' as http;

/// An in-memory version of saved rooms, saved searches (Search.Api) and the inbox (Core.Api), Phase 16, with the
/// rules the app relies on: signed-in only, idempotent saves, limits, and marking read. Synthetic data only.
class FakeAlertsServer {
  /// Saved listing IDs, newest first.
  final List<String> savedIds = [];

  /// Saved rooms that are no longer live.
  final Set<String> unavailable = {};

  /// Result cards for saved rooms that are live, by listing ID.
  final Map<String, Map<String, Object?>> cards = {};

  final List<Map<String, Object?>> searches = [];

  /// Bodies the app sent to save a search, decoded.
  final List<Map<String, Object?>> sentSearches = [];

  final List<Map<String, Object?>> inbox = [];

  Map<String, Object?> preferences = {
    'pushEnabled': true,
    'savedSearchAlerts': true,
    'wantedAlerts': true,
    'expiryReminders': true,
    'messages': true,
    'messageText': true,
  };

  /// Push devices the server knows: token to its registration.
  final Map<String, Map<String, Object?>> devices = {};

  int maxSearches = 10;
  int _ids = 0;

  void addInbox(String kind, Map<String, Object?> data, {bool read = false}) => inbox.add({
    'id': '00000000-0000-7000-9000-${(inbox.length + 1).toRadixString(16).padLeft(12, '0')}',
    'kind': kind,
    'data': data,
    'createdAt': '2026-12-18T02:00:00Z',
    'readAt': read ? '2026-12-18T03:00:00Z' : null,
  });

  int get unread => inbox.where((n) => n['readAt'] == null).length;

  (int, Object?) handle(http.Request request, {required bool signedIn}) {
    if (!signedIn) {
      return (401, {'status': 401});
    }

    final path = request.url.path;
    final method = request.method;
    Map<String, Object?> body() => request.body.isEmpty ? const {} : jsonDecode(request.body) as Map<String, Object?>;

    if (path == '/search/v1/saved-listings/ids') {
      return (200, {'ids': savedIds});
    }

    if (path == '/search/v1/saved-listings' && method == 'GET') {
      return (
        200,
        {
          'items': [
            for (final id in savedIds)
              {
                'listingId': id,
                'savedAt': '2026-12-18T02:00:00Z',
                'available': !unavailable.contains(id) && cards.containsKey(id),
                'listing': unavailable.contains(id) ? null : cards[id],
              },
          ],
          'nextCursor': null,
        },
      );
    }

    final room = RegExp(r'^/search/v1/saved-listings/([0-9a-f-]{36})$').firstMatch(path);
    if (room != null) {
      final id = room.group(1)!;
      if (method == 'PUT' && !savedIds.contains(id)) {
        savedIds.insert(0, id);
      } else if (method == 'DELETE') {
        savedIds.remove(id);
      }

      return (204, null);
    }

    if (path == '/search/v1/saved-searches' && method == 'GET') {
      return (200, {'items': searches});
    }

    if (path == '/search/v1/saved-searches' && method == 'POST') {
      final sent = body();
      sentSearches.add(sent);
      if (searches.length >= maxSearches) {
        return (409, {'code': 'search.saved_searches_limit'});
      }

      final created = {
        'id': '00000000-0000-7000-a000-${(++_ids).toRadixString(16).padLeft(12, '0')}',
        'name': sent['name'],
        'filter': sent['filter'],
        'frequency': sent['frequency'],
        'alertsEnabled': sent['alertsEnabled'] ?? true,
        'createdAt': '2026-12-18T02:00:00Z',
        'updatedAt': '2026-12-18T02:00:00Z',
      };
      searches.add(created);
      return (201, created);
    }

    final search = RegExp(r'^/search/v1/saved-searches/([0-9a-f-]{36})$').firstMatch(path);
    if (search != null) {
      final index = searches.indexWhere((s) => s['id'] == search.group(1));
      if (index < 0) {
        return (404, {'code': 'search.saved_search_not_found'});
      }

      if (method == 'DELETE') {
        searches.removeAt(index);
        return (204, null);
      }

      searches[index] = {...searches[index], ...body()};
      return (200, searches[index]);
    }

    if (path == '/notifications/v1/inbox') {
      return (200, {'items': inbox.reversed.toList(), 'nextCursor': null, 'unreadCount': unread});
    }

    if (path == '/notifications/v1/inbox/unread-count') {
      return (200, {'count': unread});
    }

    if (path == '/notifications/v1/inbox/read-all') {
      for (final n in inbox) {
        n['readAt'] ??= '2026-12-18T04:00:00Z';
      }

      return (204, null);
    }

    final read = RegExp(r'^/notifications/v1/inbox/([0-9a-f-]{36})/read$').firstMatch(path);
    if (read != null) {
      final item = inbox.where((n) => n['id'] == read.group(1)).firstOrNull;
      if (item == null) {
        return (404, {'code': 'notification.not_found'});
      }

      item['readAt'] ??= '2026-12-18T04:00:00Z';
      return (204, null);
    }

    if (path == '/notifications/v1/devices' && method == 'PUT') {
      final sent = body();
      devices[sent['token']! as String] = sent;
      return (204, null);
    }

    if (path == '/notifications/v1/devices/unregister') {
      devices.remove(body()['token']);
      return (204, null);
    }

    if (path == '/notifications/v1/preferences') {
      if (method == 'PUT') {
        preferences = {...preferences, ...body()};
      }

      return (200, preferences);
    }

    return (404, {'status': 404});
  }
}
