import 'dart:convert';

import 'package:http/http.dart' as http;

import 'fake_my_ads_server.dart';

/// An in-memory drafts API with the server's rules the app relies on (Phase 13): version checks, the unit number
/// kept apart from the document, the required answers and the review decision. Synthetic data only.
class FakePostServer {
  final Map<String, Map<String, Object?>> drafts = {};
  final Map<String, List<int>> photos = {};
  final List<String> uploadTypes = [];

  /// Answers of the next uploads, instead of taking the photo.
  final List<(int, String)> failUploads = [];
  int _ids = 0;

  /// When set, the next save answers 409 `listing.draft_version_conflict` (an edit on another device).
  bool conflictNextSave = false;

  /// Fields the server refuses to save (400 with `errors`), as it names them.
  List<String> refuse = [];

  /// When true, publishing holds the listing for review as a first listing.
  bool firstListing = true;

  /// When true, the next publish answers 404 `listing.draft_not_found` (an earlier try published it; K-106).
  bool draftGoneOnPublish = false;

  /// My ads (Phase 14); a publish adds the listing here.
  final FakeMyAdsServer ads = FakeMyAdsServer();

  String _id() => '00000000-0000-7000-8000-${(++_ids).toString().padLeft(12, '0')}';

  static (int, Map<String, Object?>) _problem(int status, String code) => (status, {'status': status, 'code': code});

  Map<String, Object?> _view(Map<String, Object?> d) => {
    'id': d['id'],
    'version': d['version'],
    'data': {...(d['data']! as Map<String, Object?>), if (d['unit'] != null) 'unitNumber': d['unit']},
    'createdAt': '2026-12-20T02:00:00Z',
    'updatedAt': '2026-12-20T02:00:00Z',
  };

  static List<Map<String, Object?>> problemsOf(Map<String, Object?> data) {
    final offer = data['offer'] as Map<String, Object?>? ?? const {};
    final property = data['property'] as Map<String, Object?>? ?? const {};
    final text = data['text'] as Map<String, Object?>? ?? const {};
    return [
      if (data['postalCode'] == null)
        {'code': 'listing.field_required', 'message': 'Enter the postal code.', 'field': 'postalCode'},
      if (property['propertyType'] == null)
        {'code': 'listing.field_required', 'message': 'Choose the property type.', 'field': 'property.propertyType'},
      if (data['rooms'] == null)
        {'code': 'listing.field_required', 'message': 'Add at least one room.', 'field': 'rooms'},
      if (offer['arrangement'] == null)
        {'code': 'listing.field_required', 'message': 'Choose what you rent out.', 'field': 'offer.arrangement'},
      if (offer['arrangement'] != 'entire_property' && offer['roomIndexes'] == null)
        {'code': 'listing.field_required', 'message': 'Choose the rooms.', 'field': 'offer.roomIndexes'},
      if (offer['priceAmount'] == null)
        {'code': 'listing.field_required', 'message': 'Enter the monthly rent.', 'field': 'offer.priceAmount'},
      if (offer['priceBasis'] == null)
        {'code': 'listing.field_required', 'message': 'Say what the rent covers.', 'field': 'offer.priceBasis'},
      if (offer['availableFrom'] == null)
        {'code': 'listing.field_required', 'message': 'Enter the date.', 'field': 'offer.availableFrom'},
      if (text['titleMy'] == null && text['titleEn'] == null)
        {'code': 'listing.field_required', 'message': 'Add a title.', 'field': 'text'},
    ];
  }

  (int, Object?) handle(http.Request request) {
    final path = request.url.path;
    final method = request.method;
    if (path.startsWith('/listings/v1/my-listings') || path.startsWith('/listings/v1/listings/')) {
      final auth = request.headers['Authorization'] ?? request.headers['authorization'];
      return ads.handle(request, signedIn: auth != null && auth.startsWith('Bearer '));
    }

    final postal = RegExp(r'^/location/v1/postal-codes/(\d+)$').firstMatch(path);
    if (postal != null) {
      return postal.group(1) == '990002'
          ? (
              200,
              {
                'countryCode': 'SG',
                'postalCode': '990002',
                'block': '2',
                'street': 'Synthetic Avenue',
                'building': null,
                'location': {'latitude': 1.35, 'longitude': 103.85},
                'nearbyStations': [
                  {
                    'stationId': 1,
                    'name': {'en': 'Test Central', 'my': 'Test Central'},
                    'lines': [
                      {'lineCode': 'NS', 'stationCode': 'NS99', 'colour': '#D42E12'},
                    ],
                    'distanceM': 400,
                    'distanceKind': 'straight_line',
                  },
                ],
              },
            )
          : _problem(404, 'location.postal_code_not_found');
    }

    final auth = request.headers['Authorization'] ?? request.headers['authorization'];
    if (auth == null || !auth.startsWith('Bearer ')) {
      return _problem(401, 'auth.invalid_token');
    }

    if (path == '/media/v1/photos' && method == 'POST') {
      final type = request.headers['Content-Type'] ?? request.headers['content-type'] ?? '';
      uploadTypes.add(type);
      if (failUploads.isNotEmpty) {
        final (status, code) = failUploads.removeAt(0);
        return _problem(status, code);
      }

      if (!{'image/jpeg', 'image/png', 'image/webp'}.contains(type)) {
        return _problem(415, 'media.unsupported_type');
      }

      final id = _id();
      photos[id] = request.bodyBytes;
      return (201, {'id': id, 'width': 1600, 'height': 1200, 'urls': <String, Object?>{}});
    }

    final photo = RegExp(r'^/media/v1/photos/([0-9a-f-]{36})(/thumb)?$').firstMatch(path);
    if (photo != null) {
      final id = photo.group(1)!;
      if (method == 'DELETE') {
        return photos.remove(id) == null ? _problem(404, 'media.not_found') : (204, null);
      }

      return photos[id] == null ? _problem(404, 'media.not_found') : (200, photos[id]);
    }

    final body = request.body.isEmpty ? const <String, Object?>{} : jsonDecode(request.body) as Map<String, Object?>;
    if (path == '/listings/v1/drafts' && method == 'GET') {
      return (
        200,
        {
          'items': [
            for (final d in drafts.values)
              {
                'id': d['id'],
                'version': d['version'],
                'titleEn': ((d['data']! as Map)['text'] as Map?)?['titleEn'],
                'updatedAt': '2026-12-20T02:00:00Z',
              },
          ],
        },
      );
    }

    if (path == '/listings/v1/drafts' && method == 'POST') {
      final id = _id();
      final data = Map<String, Object?>.of(body['data']! as Map<String, Object?>);
      final unit = data.remove('unitNumber');
      drafts[id] = {'id': id, 'version': 1, 'data': data, 'unit': unit};
      return (201, _view(drafts[id]!));
    }

    final match = RegExp(r'^/listings/v1/drafts/([0-9a-f-]{36})(/check|/publish)?$').firstMatch(path);
    final draft = match == null ? null : drafts[match.group(1)!];
    if (draft == null) {
      return _problem(404, 'listing.draft_not_found');
    }

    switch ((method, match!.group(2))) {
      case ('GET', null):
        return (200, _view(draft));
      case ('PUT', null):
        if (conflictNextSave || body['version'] != draft['version']) {
          conflictNextSave = false;
          return _problem(409, 'listing.draft_version_conflict');
        }

        if (refuse.isNotEmpty) {
          return (
            400,
            {
              'status': 400,
              'code': 'listing.invalid_request',
              'errors': {
                for (final f in refuse) f: ['Not valid here.'],
              },
            },
          );
        }

        final data = Map<String, Object?>.of(body['data']! as Map<String, Object?>);
        draft['unit'] = data.remove('unitNumber');
        draft['data'] = data;
        draft['version'] = (draft['version']! as int) + 1;
        return (200, _view(draft));
      case ('DELETE', null):
        drafts.remove(draft['id']);
        return (204, null);
      case ('POST', '/check'):
        final problems = problemsOf(draft['data']! as Map<String, Object?>);
        return (
          200,
          {
            'canPublish': problems.isEmpty,
            'willBeReviewed': problems.isEmpty && firstListing,
            'problems': problems,
            'reviewReasons': [if (firstListing) 'first_listing', 'occupancy_rule_missing'],
          },
        );
      case ('POST', '/publish'):
        if (draftGoneOnPublish) {
          draftGoneOnPublish = false;
          drafts.remove(draft['id']);
          return _problem(404, 'listing.draft_not_found');
        }

        if (body['version'] != draft['version']) {
          return _problem(409, 'listing.draft_version_conflict');
        }

        if (problemsOf(draft['data']! as Map<String, Object?>).isNotEmpty) {
          return _problem(422, 'listing.publish_blocked');
        }

        drafts.remove(draft['id']);
        final listingId = _id();
        final data = draft['data']! as Map<String, Object?>;
        ads.add(
          listingId,
          state: firstListing ? 'pending_review' : 'active',
          title: ((data['text'] as Map?)?['titleEn'] as String?) ?? 'Untitled',
          data: data,
        );
        return (
          201,
          {
            'listingId': listingId,
            'state': firstListing ? 'pending_review' : 'active',
            'reviewReasons': [if (firstListing) 'first_listing'],
          },
        );
    }

    return _problem(404, 'listing.not_found');
  }
}
