import 'package:flutter/foundation.dart';

import '../../../core/widgets/price_label.dart';
import 'search_models.dart';

/// A selected station, kept with its names so chips can show it without another request.
@immutable
class SelectedStation {
  const SelectedStation({required this.id, required this.nameEn, required this.nameMy});

  final int id;
  final String? nameEn;
  final String? nameMy;

  String label(String language) => (language == 'my' ? (nameMy ?? nameEn) : (nameEn ?? nameMy)) ?? '#$id';

  @override
  bool operator ==(Object other) => other is SelectedStation && other.id == id;

  @override
  int get hashCode => id.hashCode;
}

/// A selected region or town, kept with its names like [SelectedStation].
@immutable
class SelectedArea {
  const SelectedArea({required this.id, required this.nameEn, required this.nameMy});

  final int id;
  final String? nameEn;
  final String? nameMy;

  bool get hasName => nameEn != null || nameMy != null;

  String label(String language) => (language == 'my' ? (nameMy ?? nameEn) : (nameEn ?? nameMy)) ?? '#$id';

  @override
  bool operator ==(Object other) => other is SelectedArea && other.id == id;

  @override
  int get hashCode => id.hashCode;
}

/// A postal code to search near, with its approximate point (the server rounds it to about 100 metres).
@immutable
class SelectedPoint {
  const SelectedPoint({required this.code, required this.latitude, required this.longitude});

  final String code;
  final double latitude;
  final double longitude;

  @override
  bool operator ==(Object other) => other is SelectedPoint && other.code == code;

  @override
  int get hashCode => code.hashCode;
}

/// The app's subset of `SearchFilter` v1 (SEARCH_FILTER_SPECIFICATION §2). Empty sets and nulls are not sent:
/// an unspecified filter is ignored by the API, never treated as "none".
@immutable
class SearchFilter {
  const SearchFilter({
    this.stations = const {},
    this.lines = const {},
    this.areas = const {},
    this.keywords,
    this.maxDistanceM,
    this.near,
    this.nearM,
    this.priceBasis,
    this.priceMin,
    this.priceMax,
    this.maxDeposit,
    this.noAgentFee = false,
    this.roomTypes = const {},
    this.arrangements = const {},
    this.propertyTypes = const {},
    this.cooking = const {},
    this.bathrooms = const {},
    this.furnishing = const {},
    this.beds = const {},
    this.smoking = const {},
    this.visitors = const {},
    this.pets = const {},
    this.advertiserTypes = const {},
    this.groupSize,
    this.maxSharing,
    this.ownerStaying,
    this.forGender,
    this.contactVerified = false,
    this.couplesWelcome = false,
    this.hasPhotos = false,
    this.amenities = const {},
    this.moveIn,
    this.sort = 'best_match',
  });

  final Set<SelectedStation> stations;
  final Set<String> lines;

  /// Regions and towns; a room in one of them matches even when no chosen station is near (OR, Q-6).
  final Set<SelectedArea> areas;

  /// Words that must all be in the title, the town or a station near; trimmed, never empty ([words]).
  final String? keywords;

  /// Only with stations or lines; null there means the default distance. "Any" is
  /// [SearchOptions.anyDistance] (2 km), the largest distance the server knows.
  final int? maxDistanceM;

  /// A postal code; a room within [nearDistanceM] of it matches even when it is in no other chosen place.
  final SelectedPoint? near;

  /// Only with [near]; null there means the default distance.
  final int? nearM;
  final PriceBasis? priceBasis;

  /// Whole dollars; only with [priceBasis].
  final int? priceMin;
  final int? priceMax;
  final int? maxDeposit;

  /// True sends `noAgentFee`; false leaves it out (it never means "agent fee required").
  final bool noAgentFee;
  final Set<String> roomTypes;
  final Set<String> arrangements;
  final Set<String> propertyTypes;
  final Set<String> cooking;

  /// Room facts: a room matches when any room of the offer has one of the values.
  final Set<String> bathrooms;
  final Set<String> furnishing;
  final Set<String> beds;

  /// House rules: allowed, with limits or not allowed.
  final Set<String> smoking;
  final Set<String> visitors;
  final Set<String> pets;
  final Set<String> advertiserTypes;

  /// How many people move in; the ad must state at least that many free places.
  final int? groupSize;

  /// The most people the ad may allow in all.
  final int? maxSharing;

  /// `yes`, `no` or null for any.
  final String? ownerStaying;

  /// `male`, `female` or null for any. Rooms for both fit either.
  final String? forGender;

  /// True asks for it; false leaves the filter out (it never means "without").
  final bool contactVerified;

  /// Only ads that say couples are welcome.
  final bool couplesWelcome;
  final bool hasPhotos;

  /// Amenity IDs; a listing must state all of them.
  final Set<int> amenities;
  final DateTime? moveIn;
  final String sort;

  bool get hasStations => stations.isNotEmpty || lines.isNotEmpty;

  bool get hasLocation => hasStations || areas.isNotEmpty || near != null;

  /// How many kinds of place are chosen (stations, areas, a postal code): from two on, a room needs to fit only one.
  int get placeKinds => (hasStations ? 1 : 0) + (areas.isNotEmpty ? 1 : 0) + (near != null ? 1 : 0);

  /// Filters set on the filter screen (location and sort are shown elsewhere).
  int get activeFilterCount =>
      (keywords != null ? 1 : 0) +
      (priceBasis != null ? 1 : 0) +
      (maxDeposit != null ? 1 : 0) +
      (noAgentFee ? 1 : 0) +
      (roomTypes.isNotEmpty ? 1 : 0) +
      (arrangements.isNotEmpty ? 1 : 0) +
      (propertyTypes.isNotEmpty ? 1 : 0) +
      (cooking.isNotEmpty ? 1 : 0) +
      (bathrooms.isNotEmpty ? 1 : 0) +
      (furnishing.isNotEmpty ? 1 : 0) +
      (beds.isNotEmpty ? 1 : 0) +
      (smoking.isNotEmpty ? 1 : 0) +
      (visitors.isNotEmpty ? 1 : 0) +
      (pets.isNotEmpty ? 1 : 0) +
      (advertiserTypes.isNotEmpty ? 1 : 0) +
      (groupSize != null ? 1 : 0) +
      (maxSharing != null ? 1 : 0) +
      (ownerStaying != null ? 1 : 0) +
      (forGender != null ? 1 : 0) +
      (contactVerified ? 1 : 0) +
      (couplesWelcome ? 1 : 0) +
      (hasPhotos ? 1 : 0) +
      (amenities.isNotEmpty ? 1 : 0) +
      (moveIn != null ? 1 : 0);

  /// Typed text as [keywords]: null when nothing is left. The server refuses control characters.
  static String? words(String text) {
    final clean = text.replaceAll(RegExp(r'[\x00-\x1F\x7F-\x9F]'), ' ').trim();
    return clean.isEmpty ? null : clean;
  }

  /// The distance sent with stations or lines (never left to the server's default unseen).
  int get distanceM => maxDistanceM ?? SearchOptions.defaultDistance;

  int get nearDistanceM => nearM ?? SearchOptions.defaultPointDistance;

  /// The server refuses `nearest_mrt` without stations or lines, `nearest_point` without a point and price sorts without a basis; then the default
  /// order is used (and the sort sheet says why).
  String get effectiveSort => switch (sort) {
    'nearest_mrt' when !hasStations => 'best_match',
    'nearest_point' when near == null => 'best_match',
    _ when SearchOptions.priceSorts.contains(sort) && priceBasis == null => 'best_match',
    _ => sort,
  };

  Map<String, Object?> toJson({required String country}) {
    List<T> sorted<T extends Comparable<Object>>(Iterable<T> values) => values.toList()..sort();

    return {
      'filterVersion': 1,
      'country': country,
      if (hasLocation)
        'location': {
          if (stations.isNotEmpty) 'stations': sorted(stations.map((s) => s.id)),
          if (lines.isNotEmpty) 'lines': sorted(lines),
          if (hasStations) 'maxDistanceM': distanceM,
          if (areas.isNotEmpty) 'areas': sorted(areas.map((a) => a.id)),
          if (near case final point?)
            'point': {
              'lat': point.latitude,
              'lng': point.longitude,
              'radiusM': nearDistanceM,
              // Only a name for the point, so that a saved search can say it.
              'postalCode': point.code,
            },
        },
      'keywords': ?keywords,
      if (priceBasis != null) 'price': {'basis': priceBasis!.apiValue, 'min': ?priceMin, 'max': ?priceMax},
      'maxDeposit': ?maxDeposit,
      if (noAgentFee) 'noAgentFee': true,
      if (roomTypes.isNotEmpty) 'roomTypes': sorted(roomTypes),
      if (arrangements.isNotEmpty) 'arrangements': sorted(arrangements),
      if (propertyTypes.isNotEmpty) 'propertyTypes': sorted(propertyTypes),
      if (cooking.isNotEmpty) 'cooking': sorted(cooking),
      if (bathrooms.isNotEmpty) 'bathroomTypes': sorted(bathrooms),
      if (furnishing.isNotEmpty) 'furnishing': sorted(furnishing),
      if (beds.isNotEmpty) 'bedTypes': sorted(beds),
      if (smoking.isNotEmpty) 'smoking': sorted(smoking),
      if (visitors.isNotEmpty) 'visitors': sorted(visitors),
      if (pets.isNotEmpty) 'pets': sorted(pets),
      if (advertiserTypes.isNotEmpty) 'advertiserTypes': sorted(advertiserTypes),
      'groupSize': ?groupSize,
      'maxSharing': ?maxSharing,
      'ownerStaying': ?ownerStaying,
      'forGender': ?forGender,
      if (contactVerified) 'contactVerified': true,
      if (couplesWelcome) 'couplesWelcome': true,
      if (hasPhotos) 'hasPhotos': true,
      if (amenities.isNotEmpty) 'requiredAmenities': sorted(amenities),
      if (moveIn != null) 'availability': {'moveIn': _date(moveIn!)},
      'sort': effectiveSort,
    };
  }

  static String _date(DateTime d) =>
      '${d.year.toString().padLeft(4, '0')}-${d.month.toString().padLeft(2, '0')}-${d.day.toString().padLeft(2, '0')}';

  SearchFilter copyWith({
    Set<SelectedStation>? stations,
    Set<String>? lines,
    Set<SelectedArea>? areas,
    ValueGetter<String?>? keywords,
    ValueGetter<int?>? maxDistanceM,
    ValueGetter<SelectedPoint?>? near,
    ValueGetter<int?>? nearM,
    ValueGetter<PriceBasis?>? priceBasis,
    ValueGetter<int?>? priceMin,
    ValueGetter<int?>? priceMax,
    ValueGetter<int?>? maxDeposit,
    bool? noAgentFee,
    Set<String>? roomTypes,
    Set<String>? arrangements,
    Set<String>? propertyTypes,
    Set<String>? cooking,
    Set<String>? bathrooms,
    Set<String>? furnishing,
    Set<String>? beds,
    Set<String>? smoking,
    Set<String>? visitors,
    Set<String>? pets,
    Set<String>? advertiserTypes,
    ValueGetter<int?>? groupSize,
    ValueGetter<int?>? maxSharing,
    ValueGetter<String?>? ownerStaying,
    ValueGetter<String?>? forGender,
    bool? contactVerified,
    bool? couplesWelcome,
    bool? hasPhotos,
    Set<int>? amenities,
    ValueGetter<DateTime?>? moveIn,
    String? sort,
  }) => SearchFilter(
    stations: stations ?? this.stations,
    lines: lines ?? this.lines,
    areas: areas ?? this.areas,
    keywords: keywords != null ? keywords() : this.keywords,
    maxDistanceM: maxDistanceM != null ? maxDistanceM() : this.maxDistanceM,
    near: near != null ? near() : this.near,
    nearM: nearM != null ? nearM() : this.nearM,
    priceBasis: priceBasis != null ? priceBasis() : this.priceBasis,
    priceMin: priceMin != null ? priceMin() : this.priceMin,
    priceMax: priceMax != null ? priceMax() : this.priceMax,
    maxDeposit: maxDeposit != null ? maxDeposit() : this.maxDeposit,
    noAgentFee: noAgentFee ?? this.noAgentFee,
    roomTypes: roomTypes ?? this.roomTypes,
    arrangements: arrangements ?? this.arrangements,
    propertyTypes: propertyTypes ?? this.propertyTypes,
    cooking: cooking ?? this.cooking,
    bathrooms: bathrooms ?? this.bathrooms,
    furnishing: furnishing ?? this.furnishing,
    beds: beds ?? this.beds,
    smoking: smoking ?? this.smoking,
    visitors: visitors ?? this.visitors,
    pets: pets ?? this.pets,
    advertiserTypes: advertiserTypes ?? this.advertiserTypes,
    groupSize: groupSize != null ? groupSize() : this.groupSize,
    maxSharing: maxSharing != null ? maxSharing() : this.maxSharing,
    ownerStaying: ownerStaying != null ? ownerStaying() : this.ownerStaying,
    forGender: forGender != null ? forGender() : this.forGender,
    contactVerified: contactVerified ?? this.contactVerified,
    couplesWelcome: couplesWelcome ?? this.couplesWelcome,
    hasPhotos: hasPhotos ?? this.hasPhotos,
    amenities: amenities ?? this.amenities,
    moveIn: moveIn != null ? moveIn() : this.moveIn,
    sort: sort ?? this.sort,
  );

  /// Keeps location and sort; clears everything on the filter screen.
  SearchFilter clearedFilters() => SearchFilter(
    stations: stations,
    lines: lines,
    areas: areas,
    maxDistanceM: maxDistanceM,
    near: near,
    nearM: nearM,
    sort: sort,
  );

  /// Searches near [point], or no longer near one. The nearest rooms come first unless another order was chosen.
  SearchFilter withPoint(SelectedPoint? point, int? meters) => copyWith(
    near: () => point,
    nearM: () => point == null ? null : meters,
    sort: point != null && near == null && sort == 'best_match' ? 'nearest_point' : null,
  );

  @override
  bool operator ==(Object other) =>
      other is SearchFilter &&
      setEquals(other.stations, stations) &&
      setEquals(other.lines, lines) &&
      setEquals(other.areas, areas) &&
      other.keywords == keywords &&
      other.maxDistanceM == maxDistanceM &&
      other.near == near &&
      other.nearM == nearM &&
      other.priceBasis == priceBasis &&
      other.priceMin == priceMin &&
      other.priceMax == priceMax &&
      other.maxDeposit == maxDeposit &&
      other.noAgentFee == noAgentFee &&
      setEquals(other.roomTypes, roomTypes) &&
      setEquals(other.arrangements, arrangements) &&
      setEquals(other.propertyTypes, propertyTypes) &&
      setEquals(other.cooking, cooking) &&
      setEquals(other.bathrooms, bathrooms) &&
      setEquals(other.furnishing, furnishing) &&
      setEquals(other.beds, beds) &&
      setEquals(other.smoking, smoking) &&
      setEquals(other.visitors, visitors) &&
      setEquals(other.pets, pets) &&
      setEquals(other.advertiserTypes, advertiserTypes) &&
      other.groupSize == groupSize &&
      other.maxSharing == maxSharing &&
      other.ownerStaying == ownerStaying &&
      other.forGender == forGender &&
      other.contactVerified == contactVerified &&
      other.couplesWelcome == couplesWelcome &&
      other.hasPhotos == hasPhotos &&
      setEquals(other.amenities, amenities) &&
      other.moveIn == moveIn &&
      other.sort == sort;

  @override
  int get hashCode => Object.hashAll([
    Object.hashAllUnordered(stations),
    Object.hashAllUnordered(lines),
    Object.hashAllUnordered(areas),
    keywords,
    maxDistanceM,
    near,
    nearM,
    priceBasis,
    priceMin,
    priceMax,
    maxDeposit,
    noAgentFee,
    Object.hashAllUnordered(roomTypes),
    Object.hashAllUnordered(arrangements),
    Object.hashAllUnordered(propertyTypes),
    Object.hashAllUnordered(cooking),
    Object.hashAllUnordered(bathrooms),
    Object.hashAllUnordered(furnishing),
    Object.hashAllUnordered(beds),
    Object.hashAllUnordered(smoking),
    Object.hashAllUnordered(visitors),
    Object.hashAllUnordered(pets),
    Object.hashAllUnordered(advertiserTypes),
    groupSize,
    maxSharing,
    ownerStaying,
    forGender,
    contactVerified,
    couplesWelcome,
    hasPhotos,
    Object.hashAllUnordered(amenities),
    moveIn,
    sort,
  ]);
}
