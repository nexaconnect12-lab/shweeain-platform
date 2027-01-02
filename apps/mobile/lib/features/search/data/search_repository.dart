import 'dart:developer' as developer;

import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/api/api_client.dart';
import '../../../core/auth/auth_controller.dart';
import '../../../core/map/map_config.dart';
import '../../../core/settings/app_settings.dart';
import 'room_store.dart';
import 'search_filter.dart';
import 'search_models.dart';

/// Search, transit and listing-detail calls. Screens and tests depend on this interface, never on HTTP.
abstract interface class SearchRepository {
  /// [counted] false for a search nobody asked for: it stays out of the statistics (ADR-0024).
  /// [area] narrows it to a part of the map.
  Future<SearchResultPage> search(SearchFilter filter, {String? cursor, int? size, bool counted = true, MapArea? area});

  /// The newest rooms; without internet those of the last time, if they are still kept.
  Future<NewestRooms> newest();

  Future<int> count(SearchFilter filter);

  Future<List<StationSuggestion>> stations(String query);

  Future<List<TransitLine>> lines();

  /// Every open station with its lines.
  Future<List<StationSuggestion>> directory();

  Future<List<AreaOption>> areas();

  /// The approximate point of a postal code; null when there is no such code.
  Future<SelectedPoint?> findPostalCode(String code);

  Future<ListingDetail> listing(String id);

  /// One ad as the results show it, with its nearest station; null when search does not show it (yet).
  Future<SearchResultItem?> card(String id);
}

/// [keptAt] says when they were loaded, if that was not now.
typedef NewestRooms = ({List<SearchResultItem> items, DateTime? keptAt});

class HttpSearchRepository implements SearchRepository {
  HttpSearchRepository(
    this._api, {
    required this.country,
    required this.pageSize,
    this.language,
    this.rooms,
    bool Function()? signedIn,
  }) : signedIn = signedIn ?? _never;

  static bool _never() => false;

  /// Whether a user is signed in now (read on each call, so signing in does not rebuild the repository).
  final bool Function() signedIn;

  final RoomStore? rooms;

  final ApiClient _api;

  /// The market (agreement §1). From configuration, like everything market-specific.
  final String country;
  final int pageSize;
  final String? language;

  @override
  Future<SearchResultPage> search(
    SearchFilter filter, {
    String? cursor,
    int? size,
    bool counted = true,
    MapArea? area,
  }) async => _page(await _search(filter, cursor: cursor, size: size, counted: counted, area: area));

  @override
  Future<NewestRooms> newest() async {
    try {
      final json = await _search(const SearchFilter(sort: 'latest'));
      final page = _page(json);
      await rooms?.write((json['items']! as List).take(_roomsKept).toList());
      return (items: page.items, keptAt: null);
    } on ApiException catch (e) {
      final kept = e.failure == ApiFailure.offline || e.failure == ApiFailure.timeout ? await rooms?.read() : null;
      final items = [for (final item in kept?.items ?? const <Object?>[]) ?SearchResultItem.fromJson(item)];
      return items.isEmpty ? throw e : (items: items, keptAt: kept!.at);
    }
  }

  static const _roomsKept = 10;

  Future<Map<String, Object?>> _search(
    SearchFilter filter, {
    String? cursor,
    int? size,
    bool counted = true,
    MapArea? area,
  }) {
    final body = filter.toJson(country: country);
    return _api.postJson(
      '/search/v1/listings',
      area == null
          ? body
          : {
              ...body,
              'location': {...?body['location'] as Map<String, Object?>?, 'viewport': area.toJson()},
            },
      query: {'pageSize': '${size ?? pageSize}', 'cursor': ?cursor, if (!counted) 'counted': 'false'},
      language: language,
    );
  }

  static SearchResultPage _page(Map<String, Object?> json) {
    return _read(() {
      final raw = json['items'] as List;
      final items = [for (final item in raw) ?SearchResultItem.fromJson(item)];
      final skipped = raw.length - items.length;
      if (skipped > 0) {
        // Counts only: no IDs, filters or values (privacy).
        developer.log('Skipped $skipped search results that could not be read', name: 'shweeain.search');
      }

      return SearchResultPage(items: items, nextCursor: json['nextCursor'] as String?, skipped: skipped);
    });
  }

  @override
  Future<int> count(SearchFilter filter) async {
    final json = await _api.postJson('/search/v1/listings/count', filter.toJson(country: country), language: language);
    return _read(() => json['count']! as int);
  }

  @override
  Future<List<StationSuggestion>> stations(String query) async {
    final json = await _api.getJson(
      '/search/v1/transit/stations',
      query: {'q': query, 'country': country, 'limit': '${SearchOptions.suggestionLimit}'},
      language: language,
    );
    return _read(() => [for (final item in json['items']! as List) ?StationSuggestion.fromJson(item)]);
  }

  @override
  Future<List<TransitLine>> lines() async {
    final json = await _api.getJson('/search/v1/transit/lines', query: {'country': country}, language: language);
    return _read(() => [for (final item in json['items']! as List) ?TransitLine.fromJson(item)]);
  }

  @override
  Future<List<StationSuggestion>> directory() async {
    final json = await _api.getJson('/search/v1/transit/directory', query: {'country': country}, language: language);
    return _read(() => [for (final item in json['items']! as List) ?StationSuggestion.fromJson(item)]);
  }

  @override
  Future<List<AreaOption>> areas() async {
    final json = await _api.getJson('/search/v1/areas', query: {'country': country}, language: language);
    return _read(() => [for (final item in json['items']! as List) ?AreaOption.fromJson(item)]);
  }

  @override
  Future<SelectedPoint?> findPostalCode(String code) async {
    try {
      final json = await _api.postJson('/location/v1/search-points', {
        'country': country,
        'postalCode': code,
      }, language: language);
      return _read<SelectedPoint>(
        () => SelectedPoint(
          code: json['postalCode']! as String,
          latitude: (json['latitude']! as num).toDouble(),
          longitude: (json['longitude']! as num).toDouble(),
        ),
      );
    } on ApiException catch (e) {
      if (e.failure == ApiFailure.notFound || e.failure == ApiFailure.invalid) {
        return null;
      }

      rethrow;
    }
  }

  @override
  Future<ListingDetail> listing(String id) async {
    // IDs are UUIDs; anything else never reaches the URL.
    if (!_uuid.hasMatch(id)) {
      throw const ApiException(ApiFailure.notFound);
    }

    // Signed in, the token is sent so the advertiser's own views are not counted (Phase 14); a session that cannot be
    // refreshed falls back to an anonymous read rather than failing.
    Map<String, Object?> json;
    if (signedIn()) {
      try {
        json = await _api.getJson('/listings/v1/listings/$id', language: language, authenticated: true);
      } on ApiException catch (e) {
        if (e.failure != ApiFailure.unauthorized) {
          rethrow;
        }

        json = await _api.getJson('/listings/v1/listings/$id', language: language);
      }
    } else {
      json = await _api.getJson('/listings/v1/listings/$id', language: language);
    }

    final detail = _read(() => ListingDetail.fromJson(json));
    return detail ?? (throw const ApiException(ApiFailure.server));
  }

  @override
  Future<SearchResultItem?> card(String id) async {
    if (!_uuid.hasMatch(id)) {
      return null;
    }

    try {
      return SearchResultItem.fromJson(await _api.getJson('/search/v1/listings/$id', language: language));
    } on ApiException catch (e) {
      if (e.failure == ApiFailure.notFound) {
        return null;
      }

      rethrow;
    }
  }

  static final _uuid = RegExp(r'^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$', caseSensitive: false);

  /// A response with the wrong shape is a server failure, not a crash.
  static T _read<T>(T Function() read) {
    try {
      return read();
    } on TypeError {
      throw const ApiException(ApiFailure.server);
    }
  }
}

/// Market and page size: build settings with the agreement's defaults (Singapore, 20 per page).
const searchCountry = String.fromEnvironment('SHWEEAIN_COUNTRY', defaultValue: 'SG');

/// The market's currency, for amounts typed in filters.
const searchCurrency = String.fromEnvironment('SHWEEAIN_CURRENCY', defaultValue: 'SGD');
const searchPageSize = int.fromEnvironment('SHWEEAIN_SEARCH_PAGE_SIZE', defaultValue: 20);

final searchRepositoryProvider = Provider<SearchRepository>((ref) {
  final locale = ref.watch(appSettingsProvider.select((settings) => settings.locale));
  return HttpSearchRepository(
    ref.watch(apiClientProvider),
    country: searchCountry,
    pageSize: searchPageSize.clamp(1, 50),
    language: locale?.languageCode,
    rooms: ref.watch(roomStoreProvider),
    signedIn: () => ref.read(authControllerProvider).signedIn,
  );
});
