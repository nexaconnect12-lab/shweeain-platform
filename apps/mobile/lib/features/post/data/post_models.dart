import 'dart:convert';

/// The wizard's answers, shaped exactly like the API's draft document (`/listings/v1/drafts`, Phase 13). Kept as JSON
/// so that a question the user has not answered is simply absent: unknown is never turned into zero or false.
class DraftData {
  DraftData([Map<String, Object?>? json]) : _json = _copy(json ?? const {});

  final Map<String, Object?> _json;

  Map<String, Object?> toJson() => _copy(_json);

  /// The value at a dotted path such as `offer.priceAmount` or `rooms.0.roomType`; null when unanswered.
  Object? operator [](String path) {
    Object? node = _json;
    for (final key in path.split('.')) {
      node = switch (node) {
        final Map<String, Object?> map => map[key],
        final List<Object?> list => _at(list, int.tryParse(key)),
        _ => null,
      };
    }

    return node;
  }

  static Object? _at(List<Object?> list, int? i) => i != null && i >= 0 && i < list.length ? list[i] : null;

  String? text(String path) => this[path] is String ? this[path]! as String : null;

  num? number(String path) => this[path] is num ? this[path]! as num : null;

  List<Object?> list(String path) => this[path] is List ? List<Object?>.of(this[path]! as List) : <Object?>[];

  /// A copy with [path] set; null (or an empty string or list) removes the answer, and empty objects go with it.
  /// A number in the path is a position in a list (`rooms.0.bedType`): the item stays even without answers, so the
  /// items after it keep their position, and a position that does not exist changes nothing.
  DraftData set(String path, Object? value) {
    final copy = toJson();
    final keys = path.split('.');
    _put(copy, keys, _clean(value));
    return DraftData(copy);
  }

  List<Map<String, Object?>> get rooms => [
    for (final room in list('rooms'))
      if (room is Map<String, Object?>) room,
  ];

  List<String> get photoIds => [
    for (final id in list('photoIds'))
      if (id is String) id,
  ];

  int get step => number('step')?.toInt() ?? 0;

  static Object? _clean(Object? value) => switch (value) {
    final String s when s.trim().isEmpty => null,
    final List<Object?> l when l.isEmpty => null,
    final Map<String, Object?> m when m.isEmpty => null,
    _ => value,
  };

  static void _put(Map<String, Object?> map, List<String> keys, Object? value) {
    final key = keys.first;
    if (keys.length == 1) {
      if (value == null) {
        map.remove(key);
      } else {
        map[key] = value;
      }

      return;
    }

    if (map[key] case final List<Object?> list) {
      final item = _at(list, int.tryParse(keys[1]));
      if (item is Map<String, Object?> && keys.length > 2) {
        _put(item, keys.sublist(2), value);
      }

      return;
    }

    final child = map[key] is Map<String, Object?> ? map[key]! as Map<String, Object?> : <String, Object?>{};
    _put(child, keys.sublist(1), value);
    if (child.isEmpty) {
      map.remove(key);
    } else {
      map[key] = child;
    }
  }

  static Map<String, Object?> _copy(Map<String, Object?> json) => jsonDecode(jsonEncode(json)) as Map<String, Object?>;

  @override
  bool operator ==(Object other) => other is DraftData && jsonEncode(other._json) == jsonEncode(_json);

  @override
  int get hashCode => jsonEncode(_json).hashCode;
}

class Draft {
  const Draft({required this.id, required this.version, required this.data, required this.updatedAt});

  factory Draft.fromJson(Map<String, Object?> json) => Draft(
    id: json['id']! as String,
    version: (json['version']! as num).toInt(),
    data: DraftData(json['data']! as Map<String, Object?>),
    updatedAt: DateTime.parse(json['updatedAt']! as String),
  );

  final String id;
  final int version;
  final DraftData data;
  final DateTime updatedAt;
}

class DraftSummary {
  const DraftSummary({
    required this.id,
    required this.version,
    this.titleMy,
    this.titleEn,
    this.step,
    this.coverPhotoId,
    required this.updatedAt,
  });

  factory DraftSummary.fromJson(Map<String, Object?> json) => DraftSummary(
    id: json['id']! as String,
    version: (json['version']! as num).toInt(),
    titleMy: json['titleMy'] as String?,
    titleEn: json['titleEn'] as String?,
    step: (json['step'] as num?)?.toInt(),
    coverPhotoId: json['coverPhotoId'] as String?,
    updatedAt: DateTime.parse(json['updatedAt']! as String),
  );

  final String id;
  final int version;
  final String? titleMy;
  final String? titleEn;
  final int? step;
  final String? coverPhotoId;
  final DateTime updatedAt;
}

/// Something that stops publishing; [field] is a path in [DraftData] when the problem concerns one answer.
class DraftProblem {
  const DraftProblem({required this.code, required this.message, this.field});

  factory DraftProblem.fromJson(Map<String, Object?> json) =>
      DraftProblem(code: json['code']! as String, message: json['message']! as String, field: json['field'] as String?);

  /// The app's own code for an answer the server refused to save.
  static const refused = 'app.answer_refused';

  final String code;

  /// The API's English text, shown only when the app has no text of its own for [code].
  final String message;
  final String? field;
}

class DraftCheck {
  const DraftCheck({
    required this.canPublish,
    required this.willBeReviewed,
    required this.problems,
    required this.reviewReasons,
  });

  /// The draft could not be saved because of the answers in [fields] (as the API names them: `data.rooms[0].bedType`).
  DraftCheck.refused(List<String> fields)
    : canPublish = false,
      willBeReviewed = false,
      reviewReasons = const [],
      problems = [
        for (final field in fields.isEmpty ? const <String?>[null] : fields)
          DraftProblem(code: DraftProblem.refused, message: '', field: field),
      ];

  factory DraftCheck.fromJson(Map<String, Object?> json) => DraftCheck(
    canPublish: json['canPublish']! as bool,
    willBeReviewed: json['willBeReviewed']! as bool,
    problems: [for (final p in json['problems']! as List) DraftProblem.fromJson(p as Map<String, Object?>)],
    reviewReasons: [for (final r in json['reviewReasons']! as List) r as String],
  );

  final bool canPublish;
  final bool willBeReviewed;
  final List<DraftProblem> problems;
  final List<String> reviewReasons;
}

class PublishResult {
  const PublishResult({required this.listingId, required this.state, required this.reviewReasons});

  factory PublishResult.fromJson(Map<String, Object?> json) => PublishResult(
    listingId: json['listingId']! as String,
    state: json['state']! as String,
    reviewReasons: [for (final r in json['reviewReasons']! as List) r as String],
  );

  final String listingId;

  /// `active` or `pending_review`.
  final String state;
  final List<String> reviewReasons;

  bool get live => state == 'active';
}

class UploadedPhoto {
  const UploadedPhoto({required this.id, required this.width, required this.height});

  factory UploadedPhoto.fromJson(Map<String, Object?> json) => UploadedPhoto(
    id: json['id']! as String,
    width: (json['width']! as num).toInt(),
    height: (json['height']! as num).toInt(),
  );

  final String id;
  final int width;
  final int height;
}

class NearbyStation {
  const NearbyStation({required this.nameEn, this.nameMy, required this.codes, required this.distanceM});

  final String nameEn;
  final String? nameMy;
  final List<String> codes;
  final int distanceM;
}

/// The address found for a postal code, with nearby MRT stations (FR-LST-03).
class PostalAddress {
  const PostalAddress({
    required this.postalCode,
    this.block,
    required this.street,
    this.building,
    required this.stations,
  });

  factory PostalAddress.fromJson(Map<String, Object?> json) => PostalAddress(
    postalCode: json['postalCode']! as String,
    block: json['block'] as String?,
    street: json['street']! as String,
    building: json['building'] as String?,
    stations: [
      for (final s in json['nearbyStations']! as List)
        NearbyStation(
          nameEn: ((s as Map<String, Object?>)['name']! as Map<String, Object?>)['en']! as String,
          nameMy: (s['name']! as Map<String, Object?>)['my'] as String?,
          codes: [for (final l in s['lines']! as List) (l as Map<String, Object?>)['stationCode']! as String],
          distanceM: (s['distanceM']! as num).toInt(),
        ),
    ],
  );

  final String postalCode;
  final String? block;
  final String street;
  final String? building;
  final List<NearbyStation> stations;

  String get line => [if (block != null) 'Blk $block', street, ?building].join(', ');
}
