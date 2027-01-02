import 'dart:async';
import 'dart:convert';

import 'package:http/http.dart' as http;
import 'package:http/testing.dart';

import 'fake_ai_server.dart';
import 'fake_alerts_server.dart';
import 'fake_appeals_server.dart';
import 'fake_messaging_server.dart';
import 'fake_post_server.dart';
import 'fake_reports_server.dart';
import 'fake_wanted_server.dart';

export 'fake_ai_server.dart';
export 'fake_alerts_server.dart';
export 'fake_appeals_server.dart';
export 'fake_messaging_server.dart';
export 'fake_post_server.dart';
export 'fake_reports_server.dart';
export 'fake_wanted_server.dart';

/// An in-memory gateway with synthetic data (no real listings, places or people). Records every request so tests
/// can check exactly what the app sent.
class FakeApi {
  FakeApi({List<Map<String, Object?>>? listings, Map<String, Map<String, Object?>>? details, this.count})
    : listings = listings ?? [],
      details = details ?? {};

  final List<Map<String, Object?>> listings;
  final Map<String, Map<String, Object?>> details;

  /// The answer of the count endpoint; defaults to the number of [listings].
  int? count;

  /// Listing IDs answered with 410 (rented, expired, removed).
  final Set<String> gone = {};

  /// When set, the next requests answer with this status (and [failCode]) until [failTimes] reaches zero.
  int? failStatus;
  String? failCode;
  int failTimes = 0;

  /// When true, requests fail as if there were no connection.
  bool offline = false;

  /// Paths that fail as if there were no connection.
  final Set<String> offlinePaths = {};

  /// Photos per ad (`GET /listings/v1/limits`).
  int maxPhotos = 12;

  /// Android builds of `GET /profile/v1/app-versions`; 0: the server says nothing.
  int newestBuild = 0;
  int oldestBuild = 0;

  /// The same for the iPhone, newest and oldest; null: the server has no entry for it.
  (int, int)? iosBuilds;

  final List<http.Request> requests = [];

  /// When set, requests for later pages (with a cursor) wait for it: lets a test change the filter meanwhile.
  Completer<void>? holdLaterPages;

  /// The n-th photo upload waits for the n-th of these.
  final List<Completer<void>> holdUploads = [];
  int _uploads = 0;

  /// When set, the answer for an ad waits for it.
  Completer<void>? holdDetail;

  /// When set, the answer for a postal code waits for it.
  Completer<void>? holdPostal;

  /// When true, every later page repeats the first page with a new cursor (a misbehaving server).
  bool repeatPages = false;

  /// Search bodies the fake refused, with the fields named in the 400 answer.
  final List<Map<String, List<String>>> refused = [];

  /// Bodies of search requests, decoded.
  List<Map<String, Object?>> get searchBodies => [
    for (final r in requests)
      if (r.url.path == '/search/v1/listings') jsonDecode(r.body) as Map<String, Object?>,
  ];

  late final http.Client client = MockClient(_handle);

  /// The signed-in user's profile endpoints (Phase 12).
  final FakeProfileServer profile = FakeProfileServer();

  /// Drafts, photos and the postal lookup (Phase 13).
  final FakePostServer post = FakePostServer();

  /// Room Wanted and roommate ads (Phase 15).
  final FakeWantedServer wanted = FakeWantedServer();

  /// Saved rooms and searches, and the inbox (Phase 16).
  final FakeAlertsServer alerts = FakeAlertsServer();

  /// Conversations and contact reveals (Phase 17).
  final FakeMessagingServer messaging = FakeMessagingServer();

  /// Reports about listings and room requests (Phase 20).
  final FakeReportsServer reports = FakeReportsServer();

  final FakeAppealsServer appeals = FakeAppealsServer();

  /// AI help with an ad's text (Phase 18).
  final FakeAiServer ai = FakeAiServer();

  /// The live messaging connection (Phase 17).
  final FakeLiveSockets live = FakeLiveSockets();

  Future<http.Response> _handle(http.Request request) async {
    requests.add(request);
    if (offline || offlinePaths.contains(request.url.path)) {
      throw http.ClientException('offline', request.url);
    }

    if (failTimes > 0 && failStatus != null) {
      failTimes--;
      return _json({'status': failStatus, 'code': ?failCode}, failStatus!);
    }

    final path = request.url.path;
    if (profile.termsMissing && _needsTerms(request)) {
      return _json({'status': 403, 'code': 'profile.terms_required'}, 403);
    }

    if (path.startsWith('/listings/v1/drafts') ||
        path.startsWith('/listings/v1/my-listings') ||
        RegExp(r'^/listings/v1/listings/[0-9a-f-]{36}/shares$').hasMatch(path) ||
        path.startsWith('/media/v1/') ||
        path.startsWith('/location/v1/postal-codes/')) {
      if (path == '/media/v1/photos' && _uploads++ < holdUploads.length) {
        await holdUploads[_uploads - 1].future;
      }

      final (status, body) = post.handle(request);
      return switch (body) {
        _ when status == 204 => http.Response('', 204),
        final List<int> bytes => http.Response.bytes(bytes, status, headers: {'content-type': 'image/jpeg'}),
        final Map<String, Object?> json => _json(json, status),
        _ => _json(const {}, status),
      };
    }

    if (path.startsWith('/wanted/v1/') ||
        RegExp(r'^/search/v1/listings/[0-9a-f-]{36}/wanted-matches$').hasMatch(path)) {
      final auth = request.headers['authorization'] ?? request.headers['Authorization'];
      final (status, body) = wanted.handle(request, signedIn: auth != null && auth.startsWith('Bearer '));
      return status == 204 ? http.Response('', 204) : _json(body ?? const {}, status);
    }

    if (path.startsWith('/search/v1/saved-') || path.startsWith('/notifications/v1/')) {
      final auth = request.headers['authorization'] ?? request.headers['Authorization'];
      final (status, body) = alerts.handle(request, signedIn: auth != null && auth.startsWith('Bearer '));
      return status == 204 ? http.Response('', 204) : _json(body ?? const {}, status);
    }

    if (path.startsWith('/messaging/v1/')) {
      final auth = request.headers['authorization'] ?? request.headers['Authorization'];
      final (status, body) = messaging.handle(request, signedIn: auth != null && auth.startsWith('Bearer '));
      return status == 204 ? http.Response('', 204) : _json(body ?? const {}, status);
    }

    if (path.startsWith('/ai/v1/')) {
      final auth = request.headers['authorization'] ?? request.headers['Authorization'];
      final (status, body) = await ai.handle(request, signedIn: auth != null && auth.startsWith('Bearer '));
      return _json(body, status);
    }

    if (path.startsWith('/appeals/v1/')) {
      final auth = request.headers['authorization'] ?? request.headers['Authorization'];
      final (status, body) = appeals.handle(request, signedIn: auth != null && auth.startsWith('Bearer '));
      return _json(body, status);
    }

    if (path.startsWith('/reports/v1/')) {
      final auth = request.headers['authorization'] ?? request.headers['Authorization'];
      final (status, body) = reports.handle(request, signedIn: auth != null && auth.startsWith('Bearer '));
      // The API answers 202 Accepted without a body.
      return status == 202 ? http.Response('', 202) : _json(body ?? const {}, status);
    }

    if (path == '/profile/v1/app-versions') {
      return _json({
        'android': {'newestBuild': newestBuild, 'oldestBuild': oldestBuild},
        if (iosBuilds case (final newest, final oldest)) 'ios': {'newestBuild': newest, 'oldestBuild': oldest},
      });
    }

    if (path.startsWith('/profile/v1/')) {
      final (status, body) = profile.handle(request);
      if (path == '/profile/v1/me/export' && status == 404) {
        return http.Response.bytes(profile.exportBytes, 200, headers: {'content-type': 'application/zip'});
      }

      return status == 204 ? http.Response('', 204) : _json(body ?? const {}, status);
    }

    if (path.startsWith('/search/v1/listings') && request.method == 'POST') {
      final errors = validateSearch(jsonDecode(request.body) as Map<String, Object?>, request.url.queryParameters);
      if (errors.isNotEmpty) {
        refused.add(errors);
        return _json({'status': 400, 'code': 'search.invalid_filter', 'errors': errors}, 400);
      }
    }

    if (path == '/search/v1/listings' && request.method == 'POST') {
      final size = int.parse(request.url.queryParameters['pageSize'] ?? '20');
      final cursor = request.url.queryParameters['cursor'];
      if (cursor != null && holdLaterPages != null) {
        await holdLaterPages!.future;
      }

      final start = repeatPages ? 0 : int.parse(cursor ?? '0');
      if (repeatPages && cursor != null) {
        return _json({
          'items': listings.sublist(0, size.clamp(0, listings.length)),
          'nextCursor': '${int.parse(cursor) + size}',
          'sort': 'best_match',
          'asOf': '2026-12-18T00:00:00Z',
          'suggestions': <Object>[],
        });
      }

      final end = (start + size).clamp(0, listings.length);
      return _json({
        'items': listings.sublist(start.clamp(0, listings.length), end),
        'nextCursor': end < listings.length ? '$end' : null,
        'sort': 'best_match',
        'asOf': '2026-12-18T00:00:00Z',
        'suggestions': <Object>[],
      });
    }

    if (path == '/search/v1/listings/count' && request.method == 'POST') {
      return _json({'count': count ?? listings.length});
    }

    if (path == '/search/v1/transit/stations') {
      final q = (request.url.queryParameters['q'] ?? '').toLowerCase();
      return _json({
        'items': [
          for (final station in syntheticStations)
            if ('${(station['name']! as Map)['en']}'.toLowerCase().contains(q) ||
                (station['lines']! as List).any((l) => '${(l as Map)['stationCode']}'.toLowerCase().startsWith(q)))
              station,
        ],
      });
    }

    if (path == '/location/v1/search-points' && request.method == 'POST') {
      final code = (jsonDecode(request.body) as Map)['postalCode'];
      await holdPostal?.future;
      return code == '999999'
          ? _json({'status': 404, 'code': 'location.postal_code_not_found'}, 404)
          : _json({'countryCode': 'SG', 'postalCode': code, 'latitude': 1.301, 'longitude': 103.812});
    }

    if (path == '/listings/v1/limits') {
      return _json({'maxPhotos': maxPhotos});
    }

    if (path == '/listings/v1/amenities') {
      return _json({'groups': syntheticAmenities});
    }

    if (path == '/search/v1/areas') {
      return _json({'items': syntheticAreas});
    }

    if (path == '/search/v1/transit/directory') {
      return _json({'items': syntheticStations});
    }

    if (path == '/search/v1/transit/lines') {
      return _json({'items': syntheticLines});
    }

    final card = RegExp(r'^/search/v1/listings/([0-9a-f-]{36})$').firstMatch(path)?.group(1);
    if (card != null) {
      final item = listings.where((l) => l['listingId'] == card).firstOrNull;
      return item == null ? _json({'status': 404, 'code': 'search.listing_not_found'}, 404) : _json(item);
    }

    final detail = RegExp(r'^/listings/v1/listings/([0-9a-f-]{36})$').firstMatch(path);
    if (detail != null) {
      final id = detail.group(1)!;
      if (gone.contains(id)) {
        return _json({'status': 410, 'code': 'listing.no_longer_available'}, 410);
      }

      await holdDetail?.future;
      final body = details[id];
      return body == null ? _json({'status': 404, 'code': 'listing.not_found'}, 404) : _json(body);
    }

    return _json({'status': 404}, 404);
  }

  /// The calls the server refuses before the terms are accepted (TermsApiTests has the whole list).
  static bool _needsTerms(http.Request r) =>
      r.method != 'GET' &&
      (r.url.path == '/listings/v1/drafts' ||
          r.url.path.endsWith('/publish') ||
          r.url.path == '/media/v1/photos' ||
          r.url.path == '/wanted/v1/my-requests' ||
          r.url.path == '/messaging/v1/conversations' ||
          r.url.path.endsWith('/messages'));

  static http.Response _json(Object body, [int status = 200]) => http.Response.bytes(
    utf8.encode(jsonEncode(body)),
    status,
    headers: {'content-type': 'application/json; charset=utf-8'},
  );
}

const _filterKeys = {
  'filterVersion',
  'country',
  'location',
  'price',
  'maxDeposit',
  'noDeposit',
  'noAgentFee',
  'utilitiesIncluded',
  'maxMoveInTotal',
  'roomTypes',
  'arrangements',
  'propertyTypes',
  'bathroomTypes',
  'furnishing',
  'bedTypes',
  'groupSize',
  'maxSharing',
  'cooking',
  'smoking',
  'visitors',
  'pets',
  'ownerStaying',
  'forGender',
  'couplesWelcome',
  'availability',
  'recentlyConfirmedDays',
  'requiredAmenities',
  'advertiserTypes',
  'contactVerified',
  'hasPhotos',
  'keywords',
  'excludeViewed',
  'sort',
};

/// The main rules of `SearchFilterValidator` (Search.Api) with its default settings, so a request the server would
/// refuse fails here too. Field name → messages.
Map<String, List<String>> validateSearch(Map<String, Object?> body, Map<String, String> query) {
  final errors = <String, List<String>>{};
  void add(String field, String message) => (errors[field] ??= []).add(message);

  for (final key in body.keys) {
    if (!_filterKeys.contains(key)) {
      add(key, 'Unknown field.');
    }
  }

  final pageSize = int.tryParse(query['pageSize'] ?? '20');
  if (pageSize == null || pageSize < 1 || pageSize > 50) {
    add('pageSize', 'Between 1 and 50.');
  }

  final location = body['location'] as Map<String, Object?>?;
  final stations = (location?['stations'] as List?) ?? const [];
  final lines = (location?['lines'] as List?) ?? const [];
  final hasStations = stations.isNotEmpty || lines.isNotEmpty;
  if (stations.length > 30) {
    add('location.stations', 'At most 30.');
  }
  if (lines.length > 10) {
    add('location.lines', 'At most 10.');
  }
  final distance = location?['maxDistanceM'];
  if (distance != null && (!hasStations || !const [250, 500, 800, 1000, 1500, 2000].contains(distance))) {
    add('location.maxDistanceM', 'Only with stations or lines, one of the options.');
  }

  final point = location?['point'] as Map<String, Object?>?;
  if (point != null && (point['lat'] is! num || point['lng'] is! num)) {
    add('location.point', 'lat and lng are required.');
  }
  final radius = point?['radiusM'];
  if (point != null && (radius is! int || radius < 150 || radius > 5000)) {
    add('location.point.radiusM', 'Between 150 and 5000.');
  }

  final price = body['price'] as Map<String, Object?>?;
  if (price != null && price['basis'] == null) {
    add('price.basis', 'A price filter needs a pricing basis.');
  }

  final sort = body['sort'] ?? 'best_match';
  if (sort == 'nearest_mrt' && !hasStations) {
    add('sort', 'nearest_mrt needs stations or lines.');
  }
  if (sort == 'nearest_point' && point == null) {
    add('sort', 'nearest_point needs a point.');
  }
  if ((sort == 'price_asc' || sort == 'price_desc') && price?['basis'] == null) {
    add('sort', 'Sorting by price needs price.basis.');
  }

  return errors;
}

/// A synthetic listing ID: `00000000-0000-4000-8000-0000000000NN`.
String listingId(int n) => '00000000-0000-4000-8000-${n.toString().padLeft(12, '0')}';

final syntheticLines = [
  {
    'code': 'SHL',
    'transportType': 'mrt',
    'colour': '#D42E12',
    'name': {'en': 'Synthetic Harbour Line', 'my': 'ဆင်သက်တစ် ဆိပ်ကမ်း လိုင်း'},
  },
  {
    'code': 'SGL',
    'transportType': 'mrt',
    'colour': '#009645',
    'name': {'en': 'Synthetic Garden Line', 'my': null},
  },
  for (var i = 1; i <= 9; i++)
    {
      'code': 'SX${String.fromCharCode(64 + i)}',
      'transportType': 'lrt',
      'colour': '#748477',
      'name': {'en': 'Synthetic Loop $i', 'my': null},
    },
];

const syntheticStations = [
  {
    'stationId': 101,
    'name': {'en': 'Synthetic Harbourside', 'my': 'ဆင်သက်တစ် ဆိပ်ကမ်းဘေး'},
    'lines': [
      {'lineCode': 'SHL', 'stationCode': 'SH1', 'colour': '#D42E12'},
      {'lineCode': 'SGL', 'stationCode': 'SG4', 'colour': '#009645'},
    ],
    'interchange': true,
  },
  {
    'stationId': 102,
    'name': {'en': 'Synthetic Hillview', 'my': null},
    'lines': [
      {'lineCode': 'SHL', 'stationCode': 'SH2', 'colour': '#D42E12'},
    ],
    'interchange': false,
  },
];

/// A search result as the API sends it (API_DESIGN §8). Override any field with [changes].
Map<String, Object?> syntheticItem(int n, {Map<String, Object?> changes = const {}}) => {
  'listingId': listingId(n),
  'title': {'en': 'Synthetic room $n', 'my': 'ဆင်သက်တစ် အခန်း $n'},
  'propertyType': 'hdb',
  'flatType': 'four_room',
  'arrangement': 'whole_room',
  'roomTypes': ['common'],
  'bathroomTypes': ['shared'],
  'furnishing': ['full'],
  'bedTypes': ['single'],
  'price': {'amount': '${800 + n}.00', 'currency': 'SGD', 'basis': 'per_room', 'period': 'monthly'},
  'deposit': {
    'status': 'required',
    'amount': {'amount': '800.00', 'currency': 'SGD'},
    'amountDerived': false,
  },
  'agentFee': {'status': 'none', 'amount': null},
  'utilities': 'included',
  'costEstimate': {'monthly': null, 'moveIn': null, 'complete': false},
  'occupancy': {'max': 2, 'current': 1, 'availableSpaces': 1},
  'houseRules': {
    'ownerStaying': 'yes',
    'cooking': 'light',
    'smoking': 'not_allowed',
    'visitors': 'unknown',
    'pets': 'unknown',
  },
  'lease': {'availableFrom': '2027-01-15', 'minMonths': 6, 'maxMonths': null, 'termsStated': true},
  'amenityIds': <int>[],
  'advertiserType': 'owner',
  'contactVerified': true,
  'photoCount': 0,
  'listedAt': '2026-12-01T00:00:00Z',
  'updatedAt': '2026-12-01T00:00:00Z',
  'availabilityConfirmedAt': null,
  'score': '0.5000',
  'nearestStation': {
    'stationId': 101,
    'name': {'en': 'Synthetic Harbourside', 'my': 'ဆင်သက်တစ် ဆိပ်ကမ်းဘေး'},
    'codes': ['SH1', 'SG4'],
    'lineColours': ['#D42E12', '#009645'],
    'distanceM': 450,
    'straightLine': true,
    'location': {'lat': 1.3, 'lng': 103.8},
  },
  'approximateLocation': {'lat': 1.302, 'lng': 103.802},
  ...changes,
};

/// Two regions; the second town has no Myanmar name yet.
final syntheticAreas = <Map<String, Object?>>[
  {
    'areaId': 1,
    'type': 'region',
    'parentId': null,
    'name': {'en': 'Synthetic Central', 'my': 'အလယ်ပိုင်း'},
  },
  {
    'areaId': 3,
    'type': 'planning_area',
    'parentId': 1,
    'name': {'en': 'Central Town', 'my': 'အလယ်မြို့'},
  },
  {
    'areaId': 4,
    'type': 'planning_area',
    'parentId': 1,
    'name': {'en': 'Harbour Town', 'my': null},
  },
  {
    'areaId': 2,
    'type': 'region',
    'parentId': null,
    'name': {'en': 'Synthetic West', 'my': 'အနောက်ပိုင်း'},
  },
  {
    'areaId': 5,
    'type': 'planning_area',
    'parentId': 2,
    'name': {'en': 'West Gate', 'my': null},
  },
];

/// The amenity list: number 9 is hidden, number 7 has no Myanmar name yet.
final syntheticAmenities = <Map<String, Object?>>[
  {
    'key': 'room',
    'name': {'en': 'In the room', 'my': 'အခန်းတွင်း'},
    'amenities': [
      {
        'id': 3,
        'name': {'en': 'Air conditioning', 'my': 'အဲကွန်း'},
        'active': true,
      },
      {
        'id': 9,
        'name': {'en': 'Old heater', 'my': null},
        'active': false,
      },
    ],
  },
  {
    'key': 'home',
    'name': {'en': 'In the home', 'my': 'အိမ်တွင်း'},
    'amenities': [
      {
        'id': 6,
        'name': {'en': 'Wi-Fi', 'my': 'ဝိုင်ဖိုင် (Wi-Fi)'},
        'active': true,
      },
      {
        'id': 7,
        'name': {'en': 'Washing machine', 'my': null},
        'active': true,
      },
    ],
  },
];

/// A public listing as the detail API sends it (API_DESIGN §7). Money as JSON numbers, like the API today.
Map<String, Object?> syntheticDetail(int n, {Map<String, Object?> changes = const {}}) => {
  'id': listingId(n),
  'countryCode': 'SG',
  'state': 'active',
  'title': {'en': 'Synthetic room $n', 'my': 'ဆင်သက်တစ် အခန်း $n'},
  'description': {'en': 'A synthetic description for tests.', 'my': null},
  'propertyType': 'hdb',
  'flatType': 'four_room',
  'floorAreaSqm': 90.5,
  'ownerStaying': 'yes',
  'arrangement': 'whole_room',
  'rooms': [
    {'roomType': 'common', 'bathroomType': 'shared', 'bedType': 'single', 'furnishing': 'full', 'maxOccupancy': 1},
  ],
  'price': {'amount': 800 + n, 'currency': 'SGD', 'basis': 'per_room', 'period': 'monthly'},
  'deposit': {'status': 'required', 'amount': 800, 'months': 1},
  'agentFee': {'status': 'none', 'amount': null},
  'utilities': {'status': 'separate', 'amount': 60},
  'occupancy': {'max': 3, 'current': 2, 'available': 1},
  'lease': {'availableFrom': '2027-01-15', 'minMonths': 6, 'maxMonths': 12},
  'houseRules': {'cooking': 'light', 'smoking': 'not_allowed', 'visitors': 'unknown', 'pets': 'not_allowed'},
  'amenityIds': <int>[3, 7],
  'address': {'street': 'Synthetic Avenue 1', 'building': null},
  'contactChannels': ['in_app_chat'],
  'publishedAt': '2026-12-01T00:00:00Z',
  'repostedAt': null,
  'expiresAt': '2027-01-01T00:00:00Z',
  'availabilityConfirmedAt': null,
  'number': 100000 + n,
  'views': 25,
  ...changes,
};

/// Core.Api's advertiser endpoints in memory, with the same rules and problem codes (FR-ACC-04, FR-TEN-03).
/// Accepts any bearer token except those in [rejectedTokens]; the sent code is kept in [lastCode].
class FakeProfileServer {
  final Set<String> rejectedTokens = {};
  final List<String> tokensSeen = [];

  String? advertiserType;
  String? ceaNumber;
  int declarationsVersion = 1;
  int? acceptedVersion;
  bool emailVerified = false;

  /// The user's blocks as the server lists them; undone ones are kept in [unblocked].
  final List<Map<String, Object?>> blocks = [];
  final List<String> unblocked = [];

  void addBlock(
    int n, {
    String? kind = 'listing',
    String role = 'starter',
    String? titleEn = 'Common room near Bishan',
    String? conversationId,
  }) => blocks.add({
    'blockId': '00000000-0000-7000-8000-00000000b${'$n'.padLeft(3, '0')}',
    'listingId': null,
    'createdAt': '2026-12-28T02:00:00Z',
    if (kind != null)
      'conversation': {
        'id': conversationId ?? '00000000-0000-7000-8000-00000000c${'$n'.padLeft(3, '0')}',
        'role': role,
        'subjectKind': kind,
        'titleEn': titleEn,
        'titleMy': null,
      },
  });

  /// The terms of use (ADR-0031): 0 = none required.
  int termsVersion = 0;
  int? acceptedTerms;

  bool get termsMissing => termsVersion != 0 && acceptedTerms != termsVersion;

  /// When the requested deletion is due; null when none is requested.
  String? deletionScheduledFor;

  /// Tokens that count as a recent sign-in are the ones issued after this many earlier ones (`access-N`).
  int staleTokens = 0;

  /// The export file the server sends.
  List<int> exportBytes = [0x50, 0x4b, 0x05, 0x06, ...List.filled(18, 0)];

  Map<String, Object?> get _me => {
    'displayName': null,
    'deletion': deletionScheduledFor == null
        ? null
        : {'requestedAt': '2026-12-24T02:00:00Z', 'scheduledFor': deletionScheduledFor, 'listingsHidden': true},
  };
  final List<Map<String, Object?>> contacts = [];

  /// When true, sending a code answers 503 (no provider).
  bool codesUnavailable = false;

  /// When true, WhatsApp numbers are confirmed by a message to us; [whatsAppArrives] is Meta delivering it.
  bool whatsAppChecks = false;
  void whatsAppArrives() {
    for (final c in contacts.where((c) => c['kind'] == 'whatsapp')) {
      c
        ..['verified'] = true
        ..['canVerifyByWhatsApp'] = false;
    }
  }

  String? lastCode;
  int _attempts = 0;
  int _ids = 0;

  static const _declarations = [
    {
      'id': 'authorised',
      'text': {'my': 'ဤနေရာကို ကျွန်ုပ် ပိုင်ဆိုင်ပါသည်။', 'en': 'I own this place or may rent it out.'},
    },
    {
      'id': 'accurate',
      'text': {'my': 'အချက်အလက်များ မှန်ကန်ပါသည်။', 'en': 'The details I post are true.'},
    },
  ];

  bool get _contactVerified => contacts.any((c) => c['verified'] == true && c['showOnListings'] == true);

  Map<String, Object?> get _view => {
    'advertiserType': advertiserType,
    'ceaNumber': ceaNumber,
    'ceaNumberStatus': ceaNumber == null ? null : 'declared',
    'declarations': {
      'currentVersion': declarationsVersion,
      'acceptedVersion': acceptedVersion,
      'acceptedAt': acceptedVersion == null ? null : '2026-12-19T02:00:00Z',
      'upToDate': acceptedVersion == declarationsVersion,
    },
    'emailVerified': emailVerified,
    'contactVerified': _contactVerified,
    'contactChecksAvailable': !codesUnavailable,
    'whatsAppChecksAvailable': whatsAppChecks,
    'contacts': contacts,
    // As the server: a planned deletion stops publishing.
    'readyToPublish': acceptedVersion == declarationsVersion && deletionScheduledFor == null,
  };

  static (int, Map<String, Object?>) _problem(int status, String code) => (status, {'status': status, 'code': code});

  (int, Map<String, Object?>?) handle(http.Request request) {
    final path = request.url.path;
    final method = request.method;
    if (path == '/profile/v1/declarations/current' && method == 'GET') {
      return (200, {'version': declarationsVersion, 'effectiveFrom': '2026-12-01', 'items': _declarations});
    }

    final auth = request.headers['Authorization'] ?? request.headers['authorization'];
    if (auth == null || !auth.startsWith('Bearer ') || rejectedTokens.contains(auth.substring(7))) {
      return _problem(401, 'auth.invalid_token');
    }

    tokensSeen.add(auth.substring(7));
    final body = request.body.isEmpty ? const <String, Object?>{} : jsonDecode(request.body) as Map<String, Object?>;
    if (path == '/profile/v1/account-policy') {
      return (200, {'deletionGraceDays': 14, 'deletionMaxDays': 30, 'recentSignInMinutes': 5});
    }

    final recent = int.parse(auth.split('-').last) > staleTokens;
    if (!recent && method == 'POST' && {'/profile/v1/me/deletion', '/profile/v1/me/export'}.contains(path)) {
      return _problem(403, 'auth.recent_sign_in_required');
    }

    if (path == '/profile/v1/me/blocks' && method == 'GET') {
      return (
        200,
        {
          'items': [...blocks],
        },
      );
    }

    if (path.startsWith('/profile/v1/me/blocks/') && method == 'DELETE') {
      final id = path.split('/').last;
      final before = blocks.length;
      blocks.removeWhere((b) => b['blockId'] == id);
      if (blocks.length == before) {
        return _problem(404, 'profile.block_not_found');
      }

      unblocked.add(id);
      return (204, null);
    }

    if (path == '/profile/v1/me/deletion') {
      deletionScheduledFor = method == 'POST' ? '2027-01-07T02:00:00Z' : null;
      return (method == 'POST' ? 202 : 200, _me);
    }

    if (path == '/profile/v1/me/terms') {
      if (method == 'POST') {
        if (body['version'] != termsVersion) {
          return _problem(409, 'profile.terms_outdated');
        }

        acceptedTerms = termsVersion;
      }

      return (200, {'requiredVersion': termsVersion, 'acceptedVersion': acceptedTerms, 'acceptedAt': null});
    }

    if (path == '/profile/v1/me' && method == 'GET') {
      return (200, _me);
    }

    if (path == '/profile/v1/me/advertiser' && method == 'GET') {
      return advertiserType == null ? _problem(404, 'profile.advertiser_required') : (200, _view);
    }

    if (path == '/profile/v1/me/advertiser' && method == 'PUT') {
      final type = body['advertiserType'];
      if (type is! String || !{'owner', 'authorised_tenant', 'agent'}.contains(type)) {
        return _problem(400, 'profile.invalid_request');
      }

      final cea = (body['ceaNumber'] as String?)?.replaceAll(' ', '').toUpperCase();
      if (type == 'agent' && (cea == null || !RegExp(r'^(R[0-9]{6}|L[0-9]{7})[A-Z]$').hasMatch(cea))) {
        return _problem(400, cea == null ? 'profile.cea_number_required' : 'profile.cea_number_invalid');
      }

      advertiserType = type;
      ceaNumber = type == 'agent' ? cea : null;
      return (200, _view);
    }

    if (advertiserType == null) {
      return _problem(404, 'profile.advertiser_required');
    }

    if (path == '/profile/v1/me/advertiser/declarations' && method == 'POST') {
      if (body['version'] != declarationsVersion) {
        return _problem(409, 'profile.declarations_outdated');
      }

      acceptedVersion = declarationsVersion;
      return (200, _view);
    }

    if (path == '/profile/v1/me/contacts' && method == 'POST') {
      final kind = body['kind']! as String;
      var value = (body['value']! as String).replaceAll(RegExp(r'[ \-().]'), '');
      if (kind == 'telegram') {
        value = value.replaceFirst('@', '').toLowerCase();
      } else if (!value.startsWith('+') && value.length == 8) {
        value = '+65$value';
      }

      if (kind != 'telegram' && !RegExp(r'^\+[1-9][0-9]{7,14}$').hasMatch(value)) {
        return _problem(400, 'profile.contact_value_invalid');
      }

      if (contacts.any((c) => c['kind'] == kind && c['value'] == value)) {
        return _problem(409, 'profile.contact_exists');
      }

      _ids++;
      final contact = <String, Object?>{
        'id': '00000000-0000-7000-8000-${_ids.toString().padLeft(12, '0')}',
        'kind': kind,
        'value': value,
        'showOnListings': body['showOnListings'],
        'verified': false,
        'verifiedAt': null,
        'canVerify': kind != 'telegram' && !codesUnavailable,
        'codeExpiresAt': null,
        'canVerifyByWhatsApp': kind == 'whatsapp' && whatsAppChecks,
      };
      contacts.add(contact);
      return (201, contact);
    }

    final match = RegExp(r'^/profile/v1/me/contacts/([0-9a-f-]{36})(/verification(/confirm)?|/whatsapp-check)?$')
        .firstMatch(path);
    final contact = match == null ? null : contacts.where((c) => c['id'] == match.group(1)).firstOrNull;
    if (match == null || contact == null) {
      return _problem(404, 'profile.contact_not_found');
    }

    if (match.group(2) == null && method == 'PATCH') {
      contact['showOnListings'] = body['showOnListings'];
      return (200, contact);
    }

    if (match.group(2) == null && method == 'DELETE') {
      contacts.remove(contact);
      return (204, null);
    }

    if (match.group(2) == '/whatsapp-check' && method == 'POST') {
      return (200, {'number': '6580000000', 'code': '135790', 'expiresAt': '2026-12-19T02:10:00Z'});
    }

    if (match.group(3) == null && method == 'POST') {
      if (codesUnavailable) {
        return _problem(503, 'profile.verification_unavailable');
      }

      lastCode = '246810';
      _attempts = 0;
      contact['codeExpiresAt'] = '2026-12-19T02:10:00Z';
      return (202, {'expiresAt': '2026-12-19T02:10:00Z', 'resendAfter': '2026-12-19T02:01:00Z'});
    }

    if (method == 'POST') {
      if (lastCode == null) {
        return _problem(400, 'profile.code_missing');
      }

      if (body['code'] != lastCode) {
        _attempts++;
        return _problem(400, _attempts >= 5 ? 'profile.code_attempts' : 'profile.code_wrong');
      }

      lastCode = null;
      contact['verified'] = true;
      contact['verifiedAt'] = '2026-12-19T02:01:00Z';
      contact['codeExpiresAt'] = null;
      return (200, contact);
    }

    return _problem(404, 'profile.not_found');
  }
}
