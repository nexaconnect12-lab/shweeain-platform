import 'dart:convert';

import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';

import '../../saved/data/saved_models.dart';
import 'search_filter.dart';

/// The last searches, kept on this phone only: they are never sent anywhere.
abstract interface class RecentSearchStore {
  Future<List<SearchFilter>> read();

  Future<void> write(List<SearchFilter> searches);
}

class DeviceRecentSearchStore implements RecentSearchStore {
  const DeviceRecentSearchStore([this._storage = const FlutterSecureStorage()]);

  static const _key = 'search.recent';

  final FlutterSecureStorage _storage;

  @override
  Future<List<SearchFilter>> read() async {
    try {
      return RecentSearchCodec.decode(await _storage.read(key: _key));
    } on PlatformException {
      return const [];
    }
  }

  @override
  Future<void> write(List<SearchFilter> searches) async {
    try {
      await (searches.isEmpty
          ? _storage.delete(key: _key)
          : _storage.write(key: _key, value: RecentSearchCodec.encode(searches)));
    } on PlatformException {
      // A phone that cannot keep them only loses a convenience.
    }
  }
}

/// The stored form: the filter as the API knows it, and the names of its stations and areas (the API form has only
/// their numbers).
abstract final class RecentSearchCodec {
  static String encode(List<SearchFilter> searches) => jsonEncode([
    for (final f in searches)
      {
        'filter': f.toJson(country: ''),
        'stations': {
          for (final s in f.stations) '${s.id}': [s.nameEn, s.nameMy],
        },
        'areas': {
          for (final a in f.areas) '${a.id}': [a.nameEn, a.nameMy],
        },
      },
  ]);

  /// Whatever cannot be read is left out. A move-in date that has passed is dropped from its search.
  static List<SearchFilter> decode(String? text, {DateTime? now}) {
    if (text == null) {
      return const [];
    }

    final clock = now ?? DateTime.now();
    final today = DateTime(clock.year, clock.month, clock.day);
    try {
      return [
        for (final entry in jsonDecode(text) as List)
          if (entry is Map)
            if (savedFilterFromJson(entry['filter']) case final filter?)
              filter.copyWith(
                stations: {
                  for (final s in filter.stations)
                    SelectedStation(
                      id: s.id,
                      nameEn: _name(entry['stations'], s.id, 0),
                      nameMy: _name(entry['stations'], s.id, 1),
                    ),
                },
                areas: {
                  for (final a in filter.areas)
                    SelectedArea(
                      id: a.id,
                      nameEn: _name(entry['areas'], a.id, 0),
                      nameMy: _name(entry['areas'], a.id, 1),
                    ),
                },
                moveIn: () => filter.moveIn?.isBefore(today) ?? false ? null : filter.moveIn,
              ),
      ];
    } on FormatException {
      return const [];
    } on TypeError {
      return const [];
    }
  }

  static String? _name(Object? names, int id, int index) {
    final pair = names is Map ? names['$id'] : null;
    final name = pair is List && pair.length > index ? pair[index] : null;
    return name is String ? name : null;
  }
}

final recentSearchStoreProvider = Provider<RecentSearchStore>((_) => const DeviceRecentSearchStore());
