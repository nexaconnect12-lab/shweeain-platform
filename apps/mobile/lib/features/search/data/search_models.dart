import 'package:flutter/foundation.dart';
import 'package:latlong2/latlong.dart';
import 'package:material_ui/material_ui.dart' show Color;

import '../../../core/widgets/price_label.dart';

/// Values a filter may select (API `SearchValues`). `unknown` is never selectable.
abstract final class SearchOptions {
  static const propertyTypes = ['hdb', 'condo', 'apartment', 'landed', 'shophouse', 'other'];
  static const roomTypes = ['master', 'common', 'junior', 'study', 'studio', 'utility', 'other'];
  static const arrangements = ['whole_room', 'shared_room', 'bed_space', 'entire_property'];
  static const cooking = ['full', 'light', 'none'];
  static const bathrooms = ['attached', 'shared'];
  static const furnishing = ['full', 'partial', 'none'];
  static const beds = ['single', 'super_single', 'queen', 'king', 'bunk', 'none'];
  static const houseRules = ['allowed', 'restricted', 'not_allowed'];
  static const yesNo = ['yes', 'no'];

  /// What a searcher picks; rooms for both fit either.
  static const genders = ['male', 'female'];
  static const advertiserTypes = ['owner', 'authorised_tenant', 'agent'];

  /// The largest group size and sharing the server accepts.
  static const maxPeople = 8;

  /// Letters in the search words.
  static const maxKeywordLength = 100;

  /// Straight-line distance choices in metres (agreement §6), plus "any", which is the largest distance the server
  /// precomputes ([anyDistance], 2 km): the server has no unlimited distance, so "any" says "up to 2 km".
  ///
  /// These mirror the Search.Api settings `Search:Location:DistanceOptionsMeters`, `DefaultStationDistanceMeters`,
  /// `MaxStationDistanceMeters`, `MaxStations`, `MaxLines` and `MaxAreas`; a contract test compares them with
  /// `appsettings.json` (a settings endpoint would replace the copy, K-65).
  static const distances = [250, 500, 800, 1000, 1500];
  static const anyDistance = 2000;
  static const defaultDistance = 1000;

  /// Straight-line distance choices from a postal code, up to `Search:Location:MaxPointRadiusMeters`.
  static const pointDistances = [1000, 2000, 3000, 5000];
  static const defaultPointDistance = 2000;
  static const maxStations = 30;
  static const maxLines = 10;
  static const maxAreas = 20;

  /// `Search:MaxRequiredAmenities`.
  static const maxAmenities = 20;

  /// Station suggestions per request (the API allows 1 to 20).
  static const suggestionLimit = 10;

  static const sorts = [
    'best_match',
    'price_asc',
    'price_desc',
    'lowest_move_in',
    'nearest_mrt',
    'nearest_point',
    'latest',
  ];

  /// Sorts the server accepts only with a price basis.
  static const priceSorts = {'price_asc', 'price_desc'};
}

/// Money from the API, kept in whole cents so no amount is ever rounded by floating point.
@immutable
class Money {
  const Money(this.cents, this.currency);

  final int cents;
  final String currency;

  /// For display only.
  double get amount => cents / 100;

  static final _decimal = RegExp(r'^\d{1,9}(\.\d{1,2})?$');

  /// Reads `"850.00"` (the API form) or a JSON number. Null when the value cannot be read exactly.
  static Money? parse(Object? amount, Object? currency) {
    if (currency is! String || currency.isEmpty) {
      return null;
    }

    if (amount is String && _decimal.hasMatch(amount)) {
      final parts = amount.split('.');
      final fraction = parts.length == 2 ? parts[1].padRight(2, '0') : '00';
      return Money(int.parse(parts[0]) * 100 + int.parse(fraction), currency);
    }

    if (amount is num && amount >= 0 && amount.isFinite) {
      final cents = (amount * 100).round();
      // A number with more than two decimals is not an exact amount.
      return (cents - amount * 100).abs() < 1e-6 ? Money(cents, currency) : null;
    }

    return null;
  }

  @override
  bool operator ==(Object other) => other is Money && other.cents == cents && other.currency == currency;

  @override
  int get hashCode => Object.hash(cents, currency);
}

/// Text stored in both languages. Either may be missing.
@immutable
class LocalizedText {
  const LocalizedText({this.my, this.en});

  factory LocalizedText.fromJson(Object? json) {
    final map = json is Map ? json : const {};
    return LocalizedText(my: _text(map['my']), en: _text(map['en']));
  }

  final String? my;
  final String? en;

  /// The text in [language], falling back to the other language.
  String? resolve(String language) => language == 'my' ? (my ?? en) : (en ?? my);

  static String? _text(Object? value) => value is String && value.trim().isNotEmpty ? value : null;
}

/// Null when it is missing or not a place on earth.
LatLng? parsePoint(Object? json) => switch (json) {
  {'lat': final num lat, 'lng': final num lng} when lat.abs() <= 90 && lng.abs() <= 180 => LatLng(
    lat.toDouble(),
    lng.toDouble(),
  ),
  _ => null,
};

Color? parseLineColour(Object? value) {
  if (value is! String || !RegExp(r'^#[0-9A-Fa-f]{6}$').hasMatch(value)) {
    return null;
  }

  return Color(0xFF000000 | int.parse(value.substring(1), radix: 16));
}

@immutable
class NearestStation {
  const NearestStation({
    required this.stationId,
    required this.name,
    required this.codes,
    required this.colours,
    this.distanceM,
    this.location,
  });

  static NearestStation? fromJson(Object? json) {
    if (json is! Map) {
      return null;
    }

    final id = json['stationId'];
    final distance = json['distanceM'];
    if (id is! int) {
      return null;
    }

    final colours = json['lineColours'] is List ? json['lineColours'] as List : const [];
    return NearestStation(
      stationId: id,
      name: LocalizedText.fromJson(json['name']),
      codes: [
        for (final code in (json['codes'] as List? ?? const []))
          if (code is String) code,
      ],
      colours: [for (final colour in colours) parseLineColour(colour)],
      distanceM: distance is int ? distance : null,
      location: parsePoint(json['location']),
    );
  }

  final int stationId;
  final LocalizedText name;
  final List<String> codes;
  final List<Color?> colours;

  /// Straight-line distance, rounded by the server; null when the ad names only the town.
  final int? distanceM;

  /// Null from an older server.
  final LatLng? location;
}

/// One search result (API_DESIGN §8). String enums keep their API values; `"unknown"` means not stated.
@immutable
class SearchResultItem {
  const SearchResultItem({
    required this.listingId,
    required this.title,
    required this.propertyType,
    required this.arrangement,
    required this.roomTypes,
    required this.price,
    required this.basis,
    required this.depositStatus,
    required this.deposit,
    required this.depositDerived,
    required this.agentFeeStatus,
    required this.utilities,
    required this.availableFrom,
    required this.leaseTermsStated,
    required this.availableSpaces,
    required this.cooking,
    required this.contactVerified,
    required this.photoCount,
    required this.coverPhotoId,
    required this.nearestStation,
    this.photoIds = const [],
    this.listedAt,
    this.pointMeters,
    this.forGender = 'unknown',
    this.area,
  });

  /// Null when the item cannot be shown honestly: no ID, unreadable price or a price basis this app does not know,
  /// or a field of the wrong type. Such items are skipped, never shown with a guessed value.
  static SearchResultItem? fromJson(Object? json) {
    try {
      return _fromJson(json);
    } on TypeError {
      return null;
    }
  }

  static SearchResultItem? _fromJson(Object? json) {
    if (json is! Map) {
      return null;
    }

    final id = json['listingId'];
    final priceJson = json['price'];
    if (id is! String || priceJson is! Map || priceJson['period'] != 'monthly') {
      return null;
    }

    final basis = PriceBasis.fromApi('${priceJson['basis']}');
    final price = Money.parse(priceJson['amount'], priceJson['currency']);
    final availableFrom = DateTime.tryParse('${(json['lease'] as Map?)?['availableFrom']}');
    if (basis == null || price == null || availableFrom == null) {
      return null;
    }

    final deposit = json['deposit'] as Map? ?? const {};
    final depositAmount = deposit['amount'] as Map?;
    final houseRules = json['houseRules'] as Map? ?? const {};
    final occupancy = json['occupancy'] as Map? ?? const {};
    return SearchResultItem(
      listingId: id,
      title: LocalizedText.fromJson(json['title']),
      propertyType: _enum(json['propertyType']),
      arrangement: _enum(json['arrangement']),
      roomTypes: [
        for (final type in (json['roomTypes'] as List? ?? const []))
          if (type is String) type,
      ],
      price: price,
      basis: basis,
      depositStatus: _enum(deposit['status']),
      deposit: depositAmount == null ? null : Money.parse(depositAmount['amount'], depositAmount['currency']),
      depositDerived: deposit['amountDerived'] == true,
      agentFeeStatus: _enum((json['agentFee'] as Map?)?['status']),
      utilities: _enum(json['utilities']),
      availableFrom: availableFrom,
      leaseTermsStated: (json['lease'] as Map?)?['termsStated'] == true,
      availableSpaces: occupancy['availableSpaces'] as int?,
      cooking: _enum(houseRules['cooking']),
      forGender: _enum(houseRules['forGender']),
      contactVerified: json['contactVerified'] == true,
      listedAt: DateTime.tryParse('${json['listedAt']}'),
      photoCount: json['photoCount'] is int ? json['photoCount']! as int : null,
      coverPhotoId: json['coverPhotoId'] is String ? json['coverPhotoId']! as String : null,
      photoIds: [
        for (final photo in (json['photoIds'] as List? ?? const []))
          if (photo is String) photo,
      ],
      nearestStation: NearestStation.fromJson(json['nearestStation']),
      pointMeters: json['distanceFromPointM'] as int?,
      area: parsePoint(json['approximateLocation']),
    );
  }

  final String listingId;
  final LocalizedText title;
  final String propertyType;
  final String arrangement;
  final List<String> roomTypes;
  final Money price;
  final PriceBasis basis;
  final String depositStatus;
  final Money? deposit;
  final bool depositDerived;
  final String agentFeeStatus;
  final String utilities;
  final DateTime availableFrom;
  final bool leaseTermsStated;
  final int? availableSpaces;
  final String cooking;

  /// `male`, `female` or `both`; `unknown` also when the server does not send it yet.
  final String forGender;
  final bool contactVerified;

  /// Null when the response did not say (never read as zero).
  final int? photoCount;

  /// When the ad was published.
  final DateTime? listedAt;

  /// Null when the listing has no photos.
  final String? coverPhotoId;

  /// All photos in display order; empty when the response did not name them, even if there is a cover.
  final List<String> photoIds;
  final NearestStation? nearestStation;

  /// Straight line to the searched postal code, rounded by the server; null in other searches.
  final int? pointMeters;

  /// The middle of the 150 m square the home is in, never the home; null when the ad names only the town.
  final LatLng? area;
}

String _enum(Object? value) => value is String && value.isNotEmpty ? value : 'unknown';

@immutable
class SearchResultPage {
  const SearchResultPage({required this.items, required this.nextCursor, required this.skipped});

  final List<SearchResultItem> items;
  final String? nextCursor;

  /// Items left out because they could not be read (see [SearchResultItem.fromJson]).
  final int skipped;
}

@immutable
class StationLine {
  const StationLine({required this.lineCode, required this.stationCode, required this.colour});

  final String lineCode;
  final String stationCode;
  final Color? colour;
}

@immutable
class StationSuggestion {
  const StationSuggestion({
    required this.stationId,
    required this.name,
    required this.lines,
    required this.interchange,
  });

  static StationSuggestion? fromJson(Object? json) {
    if (json is! Map || json['stationId'] is! int) {
      return null;
    }

    return StationSuggestion(
      stationId: json['stationId'] as int,
      name: LocalizedText.fromJson(json['name']),
      lines: [
        for (final line in (json['lines'] as List? ?? const []))
          if (line is Map && line['lineCode'] is String && line['stationCode'] is String)
            StationLine(
              lineCode: line['lineCode'] as String,
              stationCode: line['stationCode'] as String,
              colour: parseLineColour(line['colour']),
            ),
      ],
      interchange: json['interchange'] == true,
    );
  }

  final int stationId;
  final LocalizedText name;
  final List<StationLine> lines;
  final bool interchange;
}

/// A region, or a town with its region in [parentId].
@immutable
class AreaOption {
  const AreaOption({required this.id, required this.parentId, required this.name});

  static AreaOption? fromJson(Object? json) => json is Map && json['areaId'] is int
      ? AreaOption(
          id: json['areaId'] as int,
          parentId: json['parentId'] as int?,
          name: LocalizedText.fromJson(json['name']),
        )
      : null;

  final int id;
  final int? parentId;
  final LocalizedText name;

  String label(String language) => name.resolve(language) ?? '#$id';
}

@immutable
class TransitLine {
  const TransitLine({required this.code, required this.colour, required this.name});

  static TransitLine? fromJson(Object? json) {
    if (json is! Map || json['code'] is! String) {
      return null;
    }

    return TransitLine(
      code: json['code'] as String,
      colour: parseLineColour(json['colour']),
      name: LocalizedText.fromJson(json['name']),
    );
  }

  final String code;
  final Color? colour;
  final LocalizedText name;
}

@immutable
class ListingRoom {
  const ListingRoom({
    required this.roomType,
    required this.bathroomType,
    required this.bedType,
    required this.furnishing,
    required this.maxOccupancy,
  });

  final String roomType;
  final String bathroomType;
  final String bedType;
  final String furnishing;
  final int? maxOccupancy;
}

/// What a listing shows about its advertiser: the type, an agent's CEA number (declared by the agent, not checked
/// against the register) and the "contact verified" badge. Never an ID or a name.
class ListingAdvertiser {
  const ListingAdvertiser({required this.type, required this.ceaNumber, required this.contactVerified, this.contacts});

  static const types = {'owner', 'authorised_tenant', 'agent'};

  static ListingAdvertiser? fromJson(Object? json) => switch (json) {
    {'type': final String type, 'contactVerified': final bool verified} when types.contains(type) => ListingAdvertiser(
      type: type,
      ceaNumber: type == 'agent' && json['ceaNumber'] is String ? json['ceaNumber']! as String : null,
      contactVerified: verified,
      contacts: switch (json['contacts']) {
        final List<Object?> kinds => [...kinds.whereType<String>()],
        _ => null,
      },
    ),
    _ => null,
  };

  final String type;
  final String? ceaNumber;
  final bool contactVerified;

  /// The kinds of contact this ad really shows to signed-in people (confirmed and allowed); null from an older server.
  final List<String>? contacts;
}

/// The public listing (API_DESIGN §7). It has no contact details and no unit number.
@immutable
class ListingDetail {
  const ListingDetail({
    required this.id,
    required this.title,
    required this.description,
    required this.propertyType,
    required this.flatType,
    required this.floorAreaSqm,
    required this.ownerStaying,
    required this.arrangement,
    required this.rooms,
    required this.price,
    required this.basis,
    required this.depositStatus,
    required this.deposit,
    required this.depositMonths,
    required this.agentFeeStatus,
    required this.agentFee,
    required this.utilitiesStatus,
    required this.utilities,
    required this.maxOccupancy,
    required this.currentOccupants,
    required this.availableSpaces,
    required this.availableFrom,
    required this.minLeaseMonths,
    required this.maxLeaseMonths,
    this.forGender = 'unknown',
    this.couples = 'unknown',
    this.aircon = 'unknown',
    this.floor = 'unknown',
    required this.cooking,
    required this.smoking,
    required this.visitors,
    required this.pets,
    required this.street,
    required this.building,
    this.town,
    required this.availabilityConfirmedAt,
    this.number,
    this.postedAt,
    this.views,
    this.advertiser,
    this.photoIds = const [],
    this.contactChannels = const [],
    this.amenityIds = const {},
  });

  /// Null when the listing cannot be shown honestly (no ID, unreadable price or unknown price basis).
  static ListingDetail? fromJson(Map<String, Object?> json) {
    final id = json['id'];
    final priceJson = json['price'];
    final lease = json['lease'] as Map? ?? const {};
    if (id is! String || priceJson is! Map || priceJson['period'] != 'monthly') {
      return null;
    }

    final currency = priceJson['currency'];
    final basis = PriceBasis.fromApi('${priceJson['basis']}');
    final price = Money.parse(priceJson['amount'], currency);
    final availableFrom = DateTime.tryParse('${lease['availableFrom']}');
    if (basis == null || price == null || availableFrom == null) {
      return null;
    }

    final deposit = json['deposit'] as Map? ?? const {};
    final agentFee = json['agentFee'] as Map? ?? const {};
    final utilities = json['utilities'] as Map? ?? const {};
    final occupancy = json['occupancy'] as Map? ?? const {};
    final rules = json['houseRules'] as Map? ?? const {};
    final address = json['address'] as Map? ?? const {};
    final floorArea = json['floorAreaSqm'];
    final months = deposit['months'];
    return ListingDetail(
      id: id,
      title: LocalizedText.fromJson(json['title']),
      description: LocalizedText.fromJson(json['description']),
      propertyType: _enum(json['propertyType']),
      flatType: _enum(json['flatType']),
      floorAreaSqm: floorArea is num ? floorArea : null,
      ownerStaying: _enum(json['ownerStaying']),
      arrangement: _enum(json['arrangement']),
      rooms: [
        for (final room in (json['rooms'] as List? ?? const []))
          if (room is Map)
            ListingRoom(
              roomType: _enum(room['roomType']),
              bathroomType: _enum(room['bathroomType']),
              bedType: _enum(room['bedType']),
              furnishing: _enum(room['furnishing']),
              maxOccupancy: room['maxOccupancy'] as int?,
            ),
      ],
      price: price,
      basis: basis,
      depositStatus: _enum(deposit['status']),
      deposit: Money.parse(deposit['amount'], currency),
      depositMonths: months is num ? months : null,
      agentFeeStatus: _enum(agentFee['status']),
      agentFee: Money.parse(agentFee['amount'], currency),
      utilitiesStatus: _enum(utilities['status']),
      utilities: Money.parse(utilities['amount'], currency),
      maxOccupancy: occupancy['max'] as int?,
      currentOccupants: occupancy['current'] as int?,
      availableSpaces: occupancy['available'] as int?,
      amenityIds: {...(json['amenityIds'] as List? ?? const []).whereType<int>()},
      availableFrom: availableFrom,
      minLeaseMonths: lease['minMonths'] as int?,
      maxLeaseMonths: lease['maxMonths'] as int?,
      forGender: _enum(rules['forGender']),
      couples: _enum(rules['couples']),
      aircon: _enum(rules['aircon']),
      floor: _enum(json['floorLevel']),
      cooking: _enum(rules['cooking']),
      smoking: _enum(rules['smoking']),
      visitors: _enum(rules['visitors']),
      pets: _enum(rules['pets']),
      street: address['street'] is String ? address['street']! as String : null,
      building: address['building'] is String ? address['building']! as String : null,
      town: address['town'] is Map ? LocalizedText.fromJson(address['town']) : null,
      availabilityConfirmedAt: DateTime.tryParse('${json['availabilityConfirmedAt']}'),
      number: json['number'] is int ? json['number']! as int : null,
      postedAt: DateTime.tryParse('${json['repostedAt'] ?? json['publishedAt']}'),
      views: json['views'] is int ? json['views']! as int : null,
      advertiser: ListingAdvertiser.fromJson(json['advertiser']),
      photoIds: [
        for (final photo in (json['photos'] as List? ?? const []))
          if (photo is Map && photo['id'] is String && _photoId.hasMatch(photo['id']! as String))
            photo['id']! as String,
      ],
      contactChannels: [
        for (final channel in (json['contactChannels'] as List? ?? const []))
          if (channel is String) channel,
      ],
    );
  }

  static final _photoId = RegExp(r'^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$');

  /// Photos in the advertiser's order; the first is the cover (Phase 13).
  final List<String> photoIds;

  /// How the advertiser accepts contact: `in_app_chat`, `phone`, `whatsapp`, `telegram` or `viber` (Phase 13). The
  /// numbers and names themselves are fetched only on request (FR-MSG-03).
  /// Only what the advertiser ticked: empty means "not stated".
  final Set<int> amenityIds;
  final List<String> contactChannels;

  /// Who posted it (Phase 12); null when the advertiser has no profile or the data cannot be read.
  final ListingAdvertiser? advertiser;

  final String id;
  final LocalizedText title;
  final LocalizedText description;
  final String propertyType;
  final String flatType;
  final num? floorAreaSqm;
  final String ownerStaying;
  final String arrangement;
  final List<ListingRoom> rooms;
  final Money price;
  final PriceBasis basis;
  final String depositStatus;
  final Money? deposit;
  final num? depositMonths;
  final String agentFeeStatus;
  final Money? agentFee;
  final String utilitiesStatus;
  final Money? utilities;
  final int? maxOccupancy;
  final int? currentOccupants;
  final int? availableSpaces;
  final DateTime availableFrom;
  final int? minLeaseMonths;
  final int? maxLeaseMonths;

  /// Whom the room is for (`male`, `female`, `both`); `unknown` when the ad does not say.
  final String forGender;

  /// Whether couples are welcome, when the air-con may be used and how high the home is; `unknown` when not said.
  final String couples;
  final String aircon;
  final String floor;
  final String cooking;
  final String smoking;
  final String visitors;
  final String pets;

  /// Street and building only: the public API returns nothing more (K-70).
  final String? street;
  final String? building;

  /// In place of street and building when the home may be one household's own, such as a landed house (K-33).
  final LocalizedText? town;
  final DateTime? availabilityConfirmedAt;

  /// The number people name the ad by.
  final int? number;

  /// The latest posting or reposting.
  final DateTime? postedAt;

  /// Null while there are only a few.
  final int? views;
}

/// Groups [stations] by line. Within a line the main codes come first (EW1, EW2 before the branch CG1), then by number,
/// so that NS9 stands before NS10. A code without a number is the hub of its line (STC) and stands first.
Map<String, List<StationSuggestion>> stationsByLine(List<StationSuggestion> stations) {
  final byLine = <String, List<(StationSuggestion, String, int)>>{};
  for (final station in stations) {
    for (final line in station.lines) {
      final parts = RegExp(r'^(\D*)(\d*)').firstMatch(line.stationCode)!;
      byLine.putIfAbsent(line.lineCode, () => []).add((station, parts[1]!, int.tryParse(parts[2]!) ?? 0));
    }
  }

  return byLine.map((line, entries) {
    final sizes = <String, int>{};
    for (final (_, letters, _) in entries) {
      sizes[letters] = (sizes[letters] ?? 0) + 1;
    }

    entries.sort((a, b) {
      if ((a.$3 == 0) != (b.$3 == 0)) {
        return a.$3 == 0 ? -1 : 1;
      }

      final bySize = sizes[b.$2]!.compareTo(sizes[a.$2]!);
      final byLetters = bySize != 0 ? bySize : a.$2.compareTo(b.$2);
      return byLetters != 0 ? byLetters : a.$3.compareTo(b.$3);
    });
    // A station can have two codes of one line: shown once.
    final seen = <int>{};
    return MapEntry(line, [
      for (final (station, _, _) in entries)
        if (seen.add(station.stationId)) station,
    ]);
  });
}
