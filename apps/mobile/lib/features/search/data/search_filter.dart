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

/// The Phase 10 subset of `SearchFilter` v1 (SEARCH_FILTER_SPECIFICATION §2). Empty sets and nulls are not sent:
/// an unspecified filter is ignored by the API, never treated as "none".
@immutable
class SearchFilter {
  const SearchFilter({
    this.stations = const {},
    this.lines = const {},
    this.areas = const {},
    this.maxDistanceM,
    this.priceBasis,
    this.priceMin,
    this.priceMax,
    this.maxDeposit,
    this.noAgentFee = false,
    this.roomTypes = const {},
    this.arrangements = const {},
    this.propertyTypes = const {},
    this.cooking = const {},
    this.amenities = const {},
    this.moveIn,
    this.sort = 'best_match',
  });

  final Set<SelectedStation> stations;
  final Set<String> lines;

  /// Regions and towns; a room in one of them matches even when no chosen station is near (OR, Q-6).
  final Set<SelectedArea> areas;

  /// Only with stations or lines; null there means the default distance. "Any" is
  /// [SearchOptions.anyDistance] (2 km), the largest distance the server knows.
  final int? maxDistanceM;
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

  /// Amenity IDs; a listing must state all of them.
  final Set<int> amenities;
  final DateTime? moveIn;
  final String sort;

  bool get hasStations => stations.isNotEmpty || lines.isNotEmpty;

  bool get hasLocation => hasStations || areas.isNotEmpty;

  /// Filters set on the filter screen (location and sort are shown elsewhere).
  int get activeFilterCount =>
      (priceBasis != null ? 1 : 0) +
      (maxDeposit != null ? 1 : 0) +
      (noAgentFee ? 1 : 0) +
      (roomTypes.isNotEmpty ? 1 : 0) +
      (arrangements.isNotEmpty ? 1 : 0) +
      (propertyTypes.isNotEmpty ? 1 : 0) +
      (cooking.isNotEmpty ? 1 : 0) +
      (amenities.isNotEmpty ? 1 : 0) +
      (moveIn != null ? 1 : 0);

  /// The distance sent with stations or lines (never left to the server's default unseen).
  int get distanceM => maxDistanceM ?? SearchOptions.defaultDistance;

  /// The server refuses `nearest_mrt` without stations or lines and price sorts without a basis; then the default
  /// order is used (and the sort sheet says why).
  String get effectiveSort => switch (sort) {
    'nearest_mrt' when !hasStations => 'best_match',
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
        },
      if (priceBasis != null) 'price': {'basis': priceBasis!.apiValue, 'min': ?priceMin, 'max': ?priceMax},
      'maxDeposit': ?maxDeposit,
      if (noAgentFee) 'noAgentFee': true,
      if (roomTypes.isNotEmpty) 'roomTypes': sorted(roomTypes),
      if (arrangements.isNotEmpty) 'arrangements': sorted(arrangements),
      if (propertyTypes.isNotEmpty) 'propertyTypes': sorted(propertyTypes),
      if (cooking.isNotEmpty) 'cooking': sorted(cooking),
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
    ValueGetter<int?>? maxDistanceM,
    ValueGetter<PriceBasis?>? priceBasis,
    ValueGetter<int?>? priceMin,
    ValueGetter<int?>? priceMax,
    ValueGetter<int?>? maxDeposit,
    bool? noAgentFee,
    Set<String>? roomTypes,
    Set<String>? arrangements,
    Set<String>? propertyTypes,
    Set<String>? cooking,
    Set<int>? amenities,
    ValueGetter<DateTime?>? moveIn,
    String? sort,
  }) => SearchFilter(
    stations: stations ?? this.stations,
    lines: lines ?? this.lines,
    areas: areas ?? this.areas,
    maxDistanceM: maxDistanceM != null ? maxDistanceM() : this.maxDistanceM,
    priceBasis: priceBasis != null ? priceBasis() : this.priceBasis,
    priceMin: priceMin != null ? priceMin() : this.priceMin,
    priceMax: priceMax != null ? priceMax() : this.priceMax,
    maxDeposit: maxDeposit != null ? maxDeposit() : this.maxDeposit,
    noAgentFee: noAgentFee ?? this.noAgentFee,
    roomTypes: roomTypes ?? this.roomTypes,
    arrangements: arrangements ?? this.arrangements,
    propertyTypes: propertyTypes ?? this.propertyTypes,
    cooking: cooking ?? this.cooking,
    amenities: amenities ?? this.amenities,
    moveIn: moveIn != null ? moveIn() : this.moveIn,
    sort: sort ?? this.sort,
  );

  /// Keeps location and sort; clears everything on the filter screen.
  SearchFilter clearedFilters() =>
      SearchFilter(stations: stations, lines: lines, areas: areas, maxDistanceM: maxDistanceM, sort: sort);

  @override
  bool operator ==(Object other) =>
      other is SearchFilter &&
      setEquals(other.stations, stations) &&
      setEquals(other.lines, lines) &&
      setEquals(other.areas, areas) &&
      other.maxDistanceM == maxDistanceM &&
      other.priceBasis == priceBasis &&
      other.priceMin == priceMin &&
      other.priceMax == priceMax &&
      other.maxDeposit == maxDeposit &&
      other.noAgentFee == noAgentFee &&
      setEquals(other.roomTypes, roomTypes) &&
      setEquals(other.arrangements, arrangements) &&
      setEquals(other.propertyTypes, propertyTypes) &&
      setEquals(other.cooking, cooking) &&
      setEquals(other.amenities, amenities) &&
      other.moveIn == moveIn &&
      other.sort == sort;

  @override
  int get hashCode => Object.hash(
    Object.hashAllUnordered(stations),
    Object.hashAllUnordered(lines),
    Object.hashAllUnordered(areas),
    maxDistanceM,
    priceBasis,
    priceMin,
    priceMax,
    maxDeposit,
    noAgentFee,
    Object.hashAllUnordered(roomTypes),
    Object.hashAllUnordered(arrangements),
    Object.hashAllUnordered(propertyTypes),
    Object.hashAllUnordered(cooking),
    Object.hashAllUnordered(amenities),
    moveIn,
    sort,
  );
}
