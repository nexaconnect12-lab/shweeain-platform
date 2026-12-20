import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/api/api_client.dart';
import '../../search/data/search_filter.dart';
import '../../search/data/search_repository.dart';
import 'saved_models.dart';

/// Saved rooms and saved searches (Search.Api `/search/v1/saved-*`, Phase 16). Signed-in users only; synced across
/// the person's devices by the server.
abstract interface class SavedRepository {
  Future<Set<String>> savedIds();

  Future<SavedRoomPage> rooms({String? cursor});

  Future<void> save(String listingId);

  Future<void> remove(String listingId);

  Future<List<SavedSearch>> searches();

  Future<SavedSearch> addSearch(String name, SearchFilter filter, AlertFrequency frequency);

  Future<SavedSearch> updateSearch(String id, {String? name, AlertFrequency? frequency, bool? alertsEnabled});

  Future<void> removeSearch(String id);
}

class HttpSavedRepository implements SavedRepository {
  HttpSavedRepository(this._api, {required this.country});

  final ApiClient _api;
  final String country;

  static const _rooms = '/search/v1/saved-listings';
  static const _searches = '/search/v1/saved-searches';

  @override
  Future<Set<String>> savedIds() async {
    final json = await _api.getJson('$_rooms/ids', authenticated: true);
    return _parse(() => {for (final id in json['ids']! as List) _id(id! as String)});
  }

  @override
  Future<SavedRoomPage> rooms({String? cursor}) async {
    final json = await _api.getJson(_rooms, query: {'cursor': ?cursor}, authenticated: true);
    return _parse(
      () => SavedRoomPage(
        items: [for (final item in json['items']! as List) ?SavedRoom.fromJson(item)],
        nextCursor: json['nextCursor'] as String?,
      ),
    );
  }

  @override
  Future<void> save(String listingId) => _api.putJson('$_rooms/${_id(listingId)}', const {}, authenticated: true);

  @override
  Future<void> remove(String listingId) => _api.delete('$_rooms/${_id(listingId)}', authenticated: true);

  @override
  Future<List<SavedSearch>> searches() async {
    final json = await _api.getJson(_searches, authenticated: true);
    return _parse(() => [for (final item in json['items']! as List) ?SavedSearch.fromJson(item)]);
  }

  @override
  Future<SavedSearch> addSearch(String name, SearchFilter filter, AlertFrequency frequency) async {
    final body = filter.toJson(country: country)..remove('sort');
    final json = await _api.postJson(_searches, {
      'name': name,
      'filter': body,
      'frequency': frequency.apiValue,
      'alertsEnabled': true,
    }, authenticated: true);
    return _parse(() => SavedSearch.fromJson(json) ?? (throw const FormatException()));
  }

  @override
  Future<SavedSearch> updateSearch(String id, {String? name, AlertFrequency? frequency, bool? alertsEnabled}) async {
    final json = await _api.patchJson('$_searches/${_id(id)}', {
      'name': ?name,
      'frequency': ?frequency?.apiValue,
      'alertsEnabled': ?alertsEnabled,
    }, authenticated: true);
    return _parse(() => SavedSearch.fromJson(json) ?? (throw const FormatException()));
  }

  @override
  Future<void> removeSearch(String id) => _api.delete('$_searches/${_id(id)}', authenticated: true);

  static final _uuid = RegExp(r'^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$');

  static String _id(String id) => _uuid.hasMatch(id) ? id : throw const ApiException(ApiFailure.invalid);

  static T _parse<T>(T Function() parse) {
    try {
      return parse();
    } on FormatException {
      throw const ApiException(ApiFailure.server);
    } on TypeError {
      throw const ApiException(ApiFailure.server);
    }
  }
}

final savedRepositoryProvider = Provider<SavedRepository>(
  (ref) => HttpSavedRepository(ref.watch(apiClientProvider), country: searchCountry),
);
