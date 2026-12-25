import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../core/api/api_client.dart';
import '../search/data/search_models.dart' show LocalizedText;

/// Something a home can offer (Wi-Fi, a lift). Hidden ones ([active] false) are still named on ads that carry them,
/// but no longer offered.
@immutable
class Amenity {
  const Amenity({required this.id, required this.name, required this.active});

  final int id;
  final LocalizedText name;
  final bool active;
}

/// Amenities shown together, for example "In the room".
@immutable
class AmenityGroup {
  const AmenityGroup({required this.name, required this.amenities});

  factory AmenityGroup.fromJson(Map<String, Object?> json) => AmenityGroup(
    name: LocalizedText.fromJson(json['name']),
    amenities: [
      for (final item in json['amenities']! as List)
        if (item case {'id': final int id, 'active': final bool active})
          Amenity(id: id, name: LocalizedText.fromJson(item['name']), active: active),
    ],
  );

  final LocalizedText name;
  final List<Amenity> amenities;
}

/// The amenity list (`GET /listings/v1/amenities`), public. It changes rarely: loaded once while the app runs, and
/// again when the person taps "Try again" after a failure.
final amenitiesProvider = FutureProvider<List<AmenityGroup>>((ref) async {
  final json = await ref.watch(apiClientProvider).getJson('/listings/v1/amenities');
  try {
    return [for (final group in json['groups']! as List) AmenityGroup.fromJson(group as Map<String, Object?>)];
  } on TypeError {
    throw const ApiException(ApiFailure.server);
  }
}, retry: (_, _) => null);
