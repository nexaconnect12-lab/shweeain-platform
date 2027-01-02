import 'dart:convert';

import 'package:http/http.dart' as http;

/// An in-memory My Ads API (Phase 14) with the rules the app relies on: version checks on edits, the commands each
/// state allows, the repost confirmation and the share counter. Synthetic data only.
class FakeMyAdsServer {
  final Map<String, Map<String, Object?>> listings = {};

  /// Bodies of repost requests, decoded.
  final List<Map<String, Object?>> reposts = [];

  /// Share counts by listing.
  final Map<String, int> shares = {};

  /// When true, an edit is held for review (as if the new text had a phone number).
  bool holdEdits = false;

  /// When true, a repost waits for review (content edited while hidden was flagged).
  bool holdReposts = false;

  /// When true, the next edit answers 409 `listing.concurrent_change`.
  bool conflictNextEdit = false;

  /// Adds a listing. [repostOpen] says whether the repost cooldown has passed.
  void add(
    String id, {
    String state = 'active',
    String title = 'Common room near Test Central',
    bool expiresSoon = false,
    String? answerBy,
    bool pausedWithoutAnswer = false,
    bool repostOpen = true,
    String availableFrom = '2026-12-01',
    int views = 0,
    List<String> reviewReasons = const [],
    Map<String, Object?>? data,
  }) {
    listings[id] = {
      'id': id,
      'version': 1,
      'state': state,
      'title': title,
      'expiresSoon': expiresSoon,
      'answerBy': answerBy,
      'pausedWithoutAnswer': pausedWithoutAnswer,
      'repostOpen': repostOpen,
      'availableFrom': availableFrom,
      'priceAmount': 850,
      'priceBasis': 'per_room',
      'views': views,
      'reviewReasons': reviewReasons,
      'data':
          data ??
          {
            'countryCode': 'SG',
            'postalCode': '990002',
            'property': {'propertyType': 'hdb', 'flatType': 'four_room', 'ownerStaying': 'yes'},
            'rooms': [
              {'roomType': 'common', 'bathroomType': 'shared', 'furnishing': 'full', 'maxOccupancy': 2},
            ],
            'offer': {
              'arrangement': 'whole_room',
              'roomIndexes': [0],
              'priceAmount': 850,
              'priceBasis': 'per_room',
              'availableFrom': availableFrom,
            },
            'text': {'titleEn': title},
            'contactChannels': ['in_app_chat'],
          },
    };
  }

  static List<String> commandsOf(Map<String, Object?> l) => switch (l['state']) {
    'active' => ['edit', 'pause', 'mark_rented', 'confirm_availability', 'repost', 'archive'],
    'paused' => ['edit', 'resume', 'mark_rented', 'confirm_availability', 'archive', 'delete'],
    'expired' => ['edit', 'repost', 'archive', 'delete'],
    'rented' => ['edit', 'repost', 'archive', 'delete'],
    'pending_review' => ['archive', 'delete'],
    'rejected' => ['edit', 'resubmit', 'archive', 'delete'],
    _ => ['delete'],
  };

  Map<String, Object?> summary(Map<String, Object?> l) {
    final live = l['state'] == 'active';
    return {
      'id': l['id'],
      'version': l['version'],
      'state': l['state'],
      'titleMy': null,
      'titleEn': l['title'],
      'cover': null,
      'price': {'amount': l['priceAmount'], 'currency': 'SGD', 'basis': l['priceBasis']},
      'availableFrom': l['availableFrom'],
      'publishedAt': '2026-11-20T02:00:00Z',
      'expiresAt': live ? (l['expiresSoon']! as bool ? '2026-12-22T02:00:00Z' : '2027-01-19T02:00:00Z') : null,
      'expiresSoon': live && (l['expiresSoon']! as bool),
      'repostedAt': null,
      'repostCount': 0,
      'repostAvailableAt': commandsOf(l).contains('repost')
          ? (l['repostOpen']! as bool ? '2026-01-01T00:00:00Z' : '2099-01-01T00:00:00Z')
          : null,
      'availabilityConfirmedAt': null,
      'reviewReasons': l['reviewReasons'],
      'commands': commandsOf(l),
      'views30Days': l['views'],
      'number': 100001,
      'answerBy': live ? l['answerBy'] : null,
      'pausedWithoutAnswer': l['state'] == 'paused' && l['pausedWithoutAnswer'] == true,
      'updatedAt': '2026-12-20T02:00:00Z',
    };
  }

  Map<String, Object?> detail(Map<String, Object?> l) => {'listing': summary(l), 'data': l['data']};

  static (int, Map<String, Object?>) _problem(int status, String code) => (status, {'status': status, 'code': code});

  /// Answers `/listings/v1/my-listings…` (signed in) and `/listings/v1/listings/{id}/shares` (anonymous).
  (int, Object?) handle(http.Request request, {required bool signedIn}) {
    final path = request.url.path;
    final method = request.method;
    final share = RegExp(r'^/listings/v1/listings/([0-9a-f-]{36})/shares$').firstMatch(path);
    if (share != null && method == 'POST') {
      final id = share.group(1)!;
      if (listings[id]?['state'] != 'active') {
        return _problem(404, 'listing.not_found');
      }

      shares[id] = (shares[id] ?? 0) + 1;
      return (204, null);
    }

    if (!signedIn) {
      return _problem(401, 'auth.invalid_token');
    }

    if (path == '/listings/v1/my-listings' && method == 'GET') {
      return (
        200,
        {
          'items': [for (final l in listings.values) summary(l)],
        },
      );
    }

    final match = RegExp(r'^/listings/v1/my-listings/([0-9a-f-]{36})(?:/([a-z-]+))?$').firstMatch(path);
    final listing = match == null ? null : listings[match.group(1)!];
    if (listing == null) {
      return _problem(404, 'listing.not_found');
    }

    final body = request.body.isEmpty ? const <String, Object?>{} : jsonDecode(request.body) as Map<String, Object?>;
    void bump() => listing['version'] = (listing['version']! as int) + 1;
    (int, Object?) move(String command, String to) {
      if (!commandsOf(listing).contains(command)) {
        return _problem(409, 'listing.invalid_state');
      }

      listing['state'] = to;
      bump();
      return (200, summary(listing));
    }

    switch ((method, match!.group(2))) {
      case ('GET', null):
        return (200, detail(listing));
      case ('PUT', null):
        if (conflictNextEdit || body['version'] != listing['version']) {
          conflictNextEdit = false;
          return _problem(409, 'listing.concurrent_change');
        }

        final data = body['data']! as Map<String, Object?>;
        listing['data'] = data;
        listing['title'] = ((data['text'] as Map?)?['titleEn'] as String?) ?? listing['title'];
        bump();
        final held = holdEdits && listing['state'] == 'active';
        if (held) {
          listing['state'] = 'pending_review';
          listing['reviewReasons'] = ['contact_details_in_text'];
        }

        return (
          200,
          {
            'listing': detail(listing),
            'heldForReview': held,
            'reviewReasons': held ? ['contact_details_in_text'] : <String>[],
          },
        );
      case ('DELETE', null):
        if (!commandsOf(listing).contains('delete')) {
          return _problem(409, 'listing.invalid_state');
        }

        listings.remove(listing['id']);
        return (204, null);
      case ('POST', 'pause'):
        return move('pause', 'paused');
      case ('POST', 'resume'):
        return move('resume', 'active');
      case ('POST', 'mark-rented'):
        return move('mark_rented', 'rented');
      case ('POST', 'archive'):
        return move('archive', 'archived');
      case ('POST', 'resubmit'):
        return move('resubmit', 'pending_review');
      case ('POST', 'confirm-availability'):
        final back = listing['pausedWithoutAnswer'] == true;
        listing
          ..['answerBy'] = null
          ..['pausedWithoutAnswer'] = false;
        return move('confirm_availability', back ? 'active' : listing['state']! as String);
      case ('POST', 'repost'):
        if (!(listing['repostOpen']! as bool)) {
          return _problem(409, 'listing.repost_cooldown');
        }

        reposts.add(body);
        listing
          ..['priceAmount'] = body['priceAmount']
          ..['priceBasis'] = body['priceBasis']
          ..['availableFrom'] = body['availableFrom']
          ..['expiresSoon'] = false
          ..['repostOpen'] = false;
        return move('repost', holdReposts ? 'pending_review' : 'active');
      case ('GET', 'history'):
        return (
          200,
          {
            'items': [
              {
                'at': '2026-12-11T02:00:00Z',
                'action': 'edited',
                'stateAfter': 'active',
                'changes': ['photo_removed'],
                'priceAmount': null,
              },
              {
                'at': '2026-12-10T02:00:00Z',
                'action': 'edited',
                'stateAfter': 'active',
                'changes': ['price', 'text'],
                'priceAmount': 850,
              },
              {
                'at': '2026-11-20T02:00:00Z',
                'action': 'submitted',
                'stateAfter': 'active',
                'changes': <String>[],
                'priceAmount': null,
              },
            ],
          },
        );
      case ('GET', 'stats'):
        final days = int.parse(request.url.queryParameters['days'] ?? '30');
        return (
          200,
          {
            'from': '2026-11-21',
            'to': '2026-12-20',
            'totalViews': 12,
            'totalShares': 3,
            'days': [
              for (var i = 0; i < days; i++)
                {
                  'day': DateTime.utc(2026, 11, 21 + i).toIso8601String().substring(0, 10),
                  'views': i == days - 1 ? 12 : 0,
                  'shares': i == days - 1 ? 3 : 0,
                },
            ],
          },
        );
    }

    return _problem(404, 'listing.not_found');
  }
}
