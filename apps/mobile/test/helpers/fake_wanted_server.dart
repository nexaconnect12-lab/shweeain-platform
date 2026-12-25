import 'dart:convert';

import 'package:http/http.dart' as http;

/// An in-memory Wanted API (Phase 15) with the rules the app relies on: signed-in only, no owner identity in
/// answers, the commands each state allows, version checks, review of text with a phone number, and matching by
/// listing (found by Search, returned by Core). Synthetic data only.
class FakeWantedServer {
  /// Ads by ID; `owner` is 'me' for the signed-in user's own ads and never sent to the app.
  final Map<String, Map<String, Object?>> ads = {};

  /// Listing ID → IDs of the requests that fit it.
  final Map<String, List<String>> matches = {};

  /// Bodies the app sent to post or edit, decoded.
  final List<Map<String, Object?>> sent = [];

  int _ids = 0;

  /// Browse page size; the cursor is the offset.
  int pageSize = 20;

  /// When true, the first browse page is empty but has a cursor (requests whose listing went offline were left out).
  bool emptyFirstPage = false;

  static const lifestyle = [
    {
      'key': 'non_smoking',
      'name': {'en': 'Non-smoking', 'my': null},
    },
    {
      'key': 'quiet_home',
      'name': {'en': 'Quiet home', 'my': null},
    },
    {
      'key': 'works_night_shifts',
      'name': {'en': 'Works night shifts', 'my': null},
    },
    {
      'key': 'student',
      'name': {'en': 'Student', 'my': null},
      'active': false,
    },
  ];

  String add({
    String kind = 'room_wanted',
    String state = 'active',
    bool mine = false,
    num budget = 900,
    List<int> amenities = const [],
    List<Map<String, Object?>> areas = const [],
    String description = 'Quiet nurse looking for a common room.',
    String? id,
  }) {
    final adId = id ?? '00000000-0000-7000-8000-${(++_ids).toRadixString(16).padLeft(12, '0')}';
    ads[adId] = {
      'owner': mine ? 'me' : 'someone',
      'state': state,
      'version': 1,
      'ad': {
        'id': adId,
        'kind': kind,
        'criteria': kind == 'existing_tenant_seeking'
            ? null
            : {
                'stations': [
                  {
                    'id': 1,
                    'name': {'en': 'Test Central', 'my': null},
                    'lines': ['RD'],
                  },
                ],
                'lineCodes': <String>[],
                'maxDistanceM': 800,
                'budget': {'max': budget, 'currency': 'SGD', 'basis': 'per_person'},
                'maxDeposit': null,
                'roomTypes': ['common'],
                'arrangements': <String>[],
                'propertyTypes': <String>[],
                'cooking': <String>[],
                'groupSize': kind == 'group_seeking' ? 2 : 1,
                'maxSharing': null,
                'moveIn': '2027-02-01',
                'flexibleDays': 7,
                'leaseMonths': null,
                'preferredAmenityIds': amenities,
                'areas': areas,
              },
        'linkedListingId': kind == 'existing_tenant_seeking' ? '00000000-0000-7000-8000-0000000000a1' : null,
        'lifestyle': {
          'aboutMe': ['works_night_shifts'],
          'lookingFor': ['quiet_home'],
        },
        'description': {'my': null, 'en': description},
        'contactChannels': ['in_app_chat'],
        'postedAt': '2026-12-18T00:00:00Z',
        'mine': mine,
      },
    };
    return adId;
  }

  static List<String> commandsOf(String state) => switch (state) {
    'active' => ['edit', 'pause', 'mark_found', 'archive'],
    'paused' => ['edit', 'resume', 'mark_found', 'archive', 'delete'],
    'expired' => ['edit', 'mark_found', 'repost', 'archive', 'delete'],
    'found' => ['edit', 'repost', 'archive', 'delete'],
    'rejected' => ['edit', 'resubmit', 'archive', 'delete'],
    _ => ['delete'],
  };

  Map<String, Object?> _public(Map<String, Object?> a, {required bool viewerIsOwner}) => {
    ...(a['ad']! as Map<String, Object?>),
    'mine': viewerIsOwner && a['owner'] == 'me',
  };

  Map<String, Object?> _mine(Map<String, Object?> a) => {
    'ad': _public(a, viewerIsOwner: true),
    'state': a['state'],
    'version': a['version'],
    'reviewReasons': a['state'] == 'pending_review' ? ['contact_details_in_text'] : <String>[],
    'commands': commandsOf(a['state']! as String),
    'createdAt': '2026-12-18T00:00:00Z',
    'updatedAt': '2026-12-18T00:00:00Z',
    'publishedAt': '2026-12-18T00:00:00Z',
    'expiresAt': '2027-01-17T00:00:00Z',
    'repostAvailableAt': null,
    'removedAt': a['removedAt'],
    'repostCount': 0,
  };

  (int, Object?) handle(http.Request request, {required bool signedIn}) {
    final path = request.url.path;
    final method = request.method;
    if (path == '/wanted/v1/lifestyle-options') {
      return (200, {'items': lifestyle});
    }

    if (!signedIn) {
      return (401, {'status': 401});
    }

    if (path == '/wanted/v1/requests' && method == 'GET') {
      final kinds = request.url.queryParameters['kind']?.split(',').toSet();
      final all = [
        for (final a in ads.values)
          if (a['state'] == 'active' && (kinds == null || kinds.contains((a['ad']! as Map)['kind'])))
            _public(a, viewerIsOwner: true),
      ];
      final cursor = request.url.queryParameters['cursor'];
      if (cursor == null && emptyFirstPage) {
        return (200, {'items': <Object>[], 'nextCursor': '0'});
      }

      final start = int.parse(cursor ?? '0').clamp(0, all.length);
      final end = (start + pageSize).clamp(0, all.length);
      return (200, {'items': all.sublist(start, end), 'nextCursor': end < all.length ? '$end' : null});
    }

    // Search finds the requests (Phase 16); Core returns them in the order asked.
    final matching = RegExp(r'^/search/v1/listings/([0-9a-f-]{36})/wanted-matches$').firstMatch(path);
    if (matching != null) {
      return (200, {'requestIds': matches[matching.group(1)] ?? const <String>[]});
    }

    if (path == '/wanted/v1/requests/batch') {
      final ids = request.url.queryParameters['ids']?.split(',') ?? const <String>[];
      if (ids.length > 50) {
        return (422, {'code': 'wanted.batch_too_large'});
      }

      return (
        200,
        {
          'items': [
            for (final id in ids)
              if (ads[id] case final a? when a['state'] == 'active') _public(a, viewerIsOwner: false),
          ],
        },
      );
    }

    final one = RegExp(r'^/wanted/v1/requests/([0-9a-f-]{36})$').firstMatch(path);
    if (one != null) {
      final a = ads[one.group(1)];
      return a == null || (a['state'] != 'active' && a['owner'] != 'me')
          ? (404, {'code': 'wanted.not_found'})
          : (200, _public(a, viewerIsOwner: true));
    }

    if (path == '/wanted/v1/my-requests' && method == 'GET') {
      return (
        200,
        {
          'items': [
            for (final a in ads.values)
              if (a['owner'] == 'me' && a['state'] != 'deleted') _mine(a),
          ],
        },
      );
    }

    if (path == '/wanted/v1/my-requests' && method == 'POST') {
      final body = jsonDecode(request.body) as Map<String, Object?>;
      sent.add(body);
      final description = '${(body['description']! as Map)['en'] ?? (body['description']! as Map)['my'] ?? ''}';
      final held = RegExp(r'\d{4} ?\d{4}').hasMatch(description);
      final id = add(
        kind: body['kind']! as String,
        mine: true,
        state: held ? 'pending_review' : 'active',
        description: description,
      );
      return (201, _mine(ads[id]!));
    }

    final match = RegExp(r'^/wanted/v1/my-requests/([0-9a-f-]{36})(?:/([a-z-]+))?$').firstMatch(path);
    final a = match == null ? null : ads[match.group(1)];
    if (a == null || a['owner'] != 'me' || a['state'] == 'deleted') {
      return (404, {'code': 'wanted.not_found'});
    }

    final state = a['state']! as String;
    switch ((method, match!.group(2))) {
      case ('GET', null):
        return (200, _mine(a));
      case ('PUT', null):
        final body = jsonDecode(request.body) as Map<String, Object?>;
        sent.add(body);
        if (body['version'] != a['version']) {
          return (409, {'code': 'wanted.concurrent_change'});
        }
        final ad = a['ad']! as Map<String, Object?>;
        ad['description'] = {'my': null, 'en': (body['description']! as Map)['en']};
        a['version'] = (a['version']! as int) + 1;
        return (200, {'ad': _mine(a), 'heldForReview': false});
      case ('DELETE', null):
        if (!commandsOf(state).contains('delete')) {
          return (409, {'code': 'wanted.invalid_state'});
        }
        a['state'] = 'deleted';
        return (204, null);
      case ('POST', final String command):
        final allowed = commandsOf(state).contains(command.replaceAll('-', '_'));
        if (!allowed) {
          return (409, {'code': 'wanted.invalid_state'});
        }
        a['state'] = switch (command) {
          'pause' => 'paused',
          'resume' || 'repost' => 'active',
          'mark-found' => 'found',
          'archive' => 'archived',
          'resubmit' => 'pending_review',
          _ => state,
        };
        if (command == 'repost') {
          sent.add(jsonDecode(request.body) as Map<String, Object?>);
        }
        a['version'] = (a['version']! as int) + 1;
        return (200, _mine(a));
      default:
        return (405, null);
    }
  }
}
