import 'dart:async';
import 'dart:convert';

import 'package:http/http.dart' as http;
import 'package:http/testing.dart';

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

  final List<http.Request> requests = [];

  /// When set, requests for later pages (with a cursor) wait for it: lets a test change the filter meanwhile.
  Completer<void>? holdLaterPages;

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

  Future<http.Response> _handle(http.Request request) async {
    requests.add(request);
    if (offline) {
      throw http.ClientException('offline', request.url);
    }

    if (failTimes > 0 && failStatus != null) {
      failTimes--;
      return _json({'status': failStatus, 'code': ?failCode}, failStatus!);
    }

    final path = request.url.path;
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

    if (path == '/search/v1/transit/lines') {
      return _json({'items': syntheticLines});
    }

    final detail = RegExp(r'^/listings/v1/listings/([0-9a-f-]{36})$').firstMatch(path);
    if (detail != null) {
      final id = detail.group(1)!;
      if (gone.contains(id)) {
        return _json({'status': 410, 'code': 'listing.no_longer_available'}, 410);
      }

      final body = details[id];
      return body == null ? _json({'status': 404, 'code': 'listing.not_found'}, 404) : _json(body);
    }

    return _json({'status': 404}, 404);
  }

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

  final price = body['price'] as Map<String, Object?>?;
  if (price != null && price['basis'] == null) {
    add('price.basis', 'A price filter needs a pricing basis.');
  }

  final sort = body['sort'] ?? 'best_match';
  if (sort == 'nearest_mrt' && !hasStations) {
    add('sort', 'nearest_mrt needs stations or lines.');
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
  },
  ...changes,
};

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
  'amenityIds': <int>[],
  'address': {'block': '999', 'street': 'Synthetic Avenue 1', 'building': null, 'postalCode': '999999'},
  'location': {'latitude': 1.3, 'longitude': 103.8, 'precision': 'building'},
  'contactChannels': ['in_app_chat'],
  'publishedAt': '2026-12-01T00:00:00Z',
  'repostedAt': null,
  'expiresAt': '2027-01-01T00:00:00Z',
  'availabilityConfirmedAt': null,
  ...changes,
};
