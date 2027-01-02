import 'package:flutter/foundation.dart';

import '../../../core/widgets/price_label.dart';
import '../../search/data/search_filter.dart';
import '../../search/data/search_models.dart';

/// A room the person saved (FR-TEN-01). [listing] is null when it is no longer live: the room stays in the list,
/// shown as unavailable, until the person removes it (or 90 days pass).
@immutable
class SavedRoom {
  const SavedRoom({required this.listingId, required this.savedAt, required this.available, required this.listing});

  final String listingId;
  final DateTime savedAt;
  final bool available;
  final SearchResultItem? listing;

  static SavedRoom? fromJson(Object? json) {
    if (json is! Map) {
      return null;
    }

    final id = json['listingId'];
    final savedAt = DateTime.tryParse('${json['savedAt']}');
    final available = json['available'];
    if (id is! String || savedAt == null || available is! bool) {
      return null;
    }

    final listing = available ? SearchResultItem.fromJson(json['listing']) : null;
    return SavedRoom(listingId: id, savedAt: savedAt, available: available && listing != null, listing: listing);
  }
}

@immutable
class SavedRoomPage {
  const SavedRoomPage({required this.items, required this.nextCursor});

  final List<SavedRoom> items;
  final String? nextCursor;
}

enum AlertFrequency {
  instant('instant'),
  daily('daily');

  const AlertFrequency(this.apiValue);

  final String apiValue;

  static AlertFrequency? fromApi(Object? value) => values.where((f) => f.apiValue == value).firstOrNull;
}

/// A saved search with its alert settings (FR-SRCH-17). The filter is the server's normalised copy, without a sort.
@immutable
class SavedSearch {
  const SavedSearch({
    required this.id,
    required this.name,
    required this.filter,
    required this.frequency,
    required this.alertsEnabled,
  });

  final String id;
  final String name;
  final SearchFilter filter;
  final AlertFrequency frequency;
  final bool alertsEnabled;

  static SavedSearch? fromJson(Object? json) {
    if (json is! Map) {
      return null;
    }

    final id = json['id'];
    final name = json['name'];
    final frequency = AlertFrequency.fromApi(json['frequency']);
    final alerts = json['alertsEnabled'];
    final filter = savedFilterFromJson(json['filter']);
    if (id is! String || name is! String || frequency == null || alerts is! bool || filter == null) {
      return null;
    }

    return SavedSearch(id: id, name: name, filter: filter, frequency: frequency, alertsEnabled: alerts);
  }
}

/// The part of a stored filter this app can show and edit (the fields [SearchFilter] has). Station names are not
/// stored with a search: the chips show the station number until the person picks the station again (K-123).
SearchFilter? savedFilterFromJson(Object? json) {
  if (json is! Map) {
    return null;
  }

  try {
    Set<String> strings(Object? value) => {for (final v in (value as List?) ?? const []) v as String};
    int? whole(Object? value) => switch (value) {
      final num n => n.floor(),
      final String s => num.tryParse(s)?.floor(),
      _ => null,
    };
    final location = json['location'] as Map?;
    final point = location?['point'] as Map?;
    final near = point?['postalCode'] is String
        ? SelectedPoint(
            code: point!['postalCode'] as String,
            latitude: (point['lat'] as num).toDouble(),
            longitude: (point['lng'] as num).toDouble(),
          )
        : null;
    final price = json['price'] as Map?;
    final availability = json['availability'] as Map?;
    return SearchFilter(
      stations: {
        for (final id in (location?['stations'] as List?) ?? const [])
          SelectedStation(id: (id as num).toInt(), nameEn: null, nameMy: null),
      },
      lines: strings(location?['lines']),
      areas: {
        for (final id in (location?['areas'] as List?) ?? const [])
          SelectedArea(id: (id as num).toInt(), nameEn: null, nameMy: null),
      },
      keywords: SearchFilter.words(json['keywords'] as String? ?? ''),
      maxDistanceM: (location?['maxDistanceM'] as num?)?.toInt(),
      near: near,
      nearM: near == null ? null : (point?['radiusM'] as num?)?.toInt(),
      sort: near == null ? 'best_match' : 'nearest_point',
      priceBasis: price == null ? null : PriceBasis.fromApi('${price['basis']}'),
      priceMin: whole(price?['min']),
      priceMax: whole(price?['max']),
      maxDeposit: whole(json['maxDeposit']),
      noAgentFee: json['noAgentFee'] == true,
      roomTypes: strings(json['roomTypes']),
      arrangements: strings(json['arrangements']),
      propertyTypes: strings(json['propertyTypes']),
      cooking: strings(json['cooking']),
      bathrooms: strings(json['bathroomTypes']),
      furnishing: strings(json['furnishing']),
      beds: strings(json['bedTypes']),
      smoking: strings(json['smoking']),
      visitors: strings(json['visitors']),
      pets: strings(json['pets']),
      advertiserTypes: strings(json['advertiserTypes']),
      groupSize: whole(json['groupSize']),
      maxSharing: whole(json['maxSharing']),
      ownerStaying: json['ownerStaying'] as String?,
      forGender: json['forGender'] as String?,
      contactVerified: json['contactVerified'] == true,
      couplesWelcome: json['couplesWelcome'] == true,
      hasPhotos: json['hasPhotos'] == true,
      amenities: {for (final id in (json['requiredAmenities'] as List?) ?? const []) (id as num).toInt()},
      moveIn: availability?['moveIn'] is String ? DateTime.tryParse(availability!['moveIn'] as String) : null,
    );
  } on TypeError {
    return null;
  }
}

/// Server limits the app checks before sending (the server checks them again).
abstract final class SavedLimits {
  static const maxNameLength = 60;
}
