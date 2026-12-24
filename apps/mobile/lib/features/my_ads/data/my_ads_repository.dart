import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/api/api_client.dart';
import '../../post/data/post_models.dart';
import 'my_ads_models.dart';

/// My Ads (Core.Api `/listings/v1/my-listings`, Phase 14). Every call but [countShare] carries the access token;
/// screens and tests depend on this interface, never on HTTP.
abstract interface class MyAdsRepository {
  Future<List<MyListing>> list();

  Future<MyListingDetail> load(String id);

  /// Saves the editable parts of [data]; fails with `listing.concurrent_change` when [version] is not the stored one.
  Future<MyListingEdit> edit(String id, int version, DraftData data);

  Future<MyListing> command(String id, MyAdCommand command);

  /// Repost with the confirmed rent and move-in date (FR-LST-09).
  Future<MyListing> repost(
    String id, {
    required num priceAmount,
    required String priceBasis,
    required DateTime availableFrom,
  });

  Future<void> delete(String id);

  Future<List<ListingHistoryItem>> history(String id);

  Future<ListingStats> stats(String id, {int days = 30});

  /// Counts a share of a live listing (statistics only; anonymous).
  Future<void> countShare(String id);
}

class HttpMyAdsRepository implements MyAdsRepository {
  HttpMyAdsRepository(this._api);

  final ApiClient _api;

  static const _mine = '/listings/v1/my-listings';

  @override
  Future<List<MyListing>> list() async {
    final json = await _api.getJson(_mine, authenticated: true);
    return _parse(() => [for (final item in json['items']! as List) MyListing.fromJson(item as Map<String, Object?>)]);
  }

  @override
  Future<MyListingDetail> load(String id) async {
    final json = await _api.getJson('$_mine/${_id(id)}', authenticated: true);
    return _parse(() => MyListingDetail.fromJson(json));
  }

  @override
  Future<MyListingEdit> edit(String id, int version, DraftData data) async {
    // The address and unit number are fixed once published; the private unit number is not sent back needlessly.
    final json = await _api.putJson('$_mine/${_id(id)}', {
      'version': version,
      'data': data.set('unitNumber', null).toJson(),
    }, authenticated: true);
    return _parse(() => MyListingEdit.fromJson(json));
  }

  @override
  Future<MyListing> command(String id, MyAdCommand command) async {
    final json = await _api.postJson('$_mine/${_id(id)}/${command.path}', null, authenticated: true);
    return _parse(() => MyListing.fromJson(json));
  }

  @override
  Future<MyListing> repost(
    String id, {
    required num priceAmount,
    required String priceBasis,
    required DateTime availableFrom,
  }) async {
    final date =
        '${availableFrom.year.toString().padLeft(4, '0')}-${availableFrom.month.toString().padLeft(2, '0')}-${availableFrom.day.toString().padLeft(2, '0')}';
    final json = await _api.postJson('$_mine/${_id(id)}/repost', {
      'priceAmount': priceAmount,
      'priceBasis': priceBasis,
      'availableFrom': date,
    }, authenticated: true);
    return _parse(() => MyListing.fromJson(json));
  }

  @override
  Future<void> delete(String id) => _api.delete('$_mine/${_id(id)}', authenticated: true);

  @override
  Future<List<ListingHistoryItem>> history(String id) async {
    final json = await _api.getJson('$_mine/${_id(id)}/history', authenticated: true);
    return _parse(
      () => [for (final item in json['items']! as List) ListingHistoryItem.fromJson(item as Map<String, Object?>)],
    );
  }

  @override
  Future<ListingStats> stats(String id, {int days = 30}) async {
    final json = await _api.getJson('$_mine/${_id(id)}/stats', query: {'days': '$days'}, authenticated: true);
    return _parse(() => ListingStats.fromJson(json));
  }

  @override
  Future<void> countShare(String id) async => _api.postJson('/listings/v1/listings/${_id(id)}/shares', null);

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

final myAdsRepositoryProvider = Provider<MyAdsRepository>((ref) => HttpMyAdsRepository(ref.watch(apiClientProvider)));
