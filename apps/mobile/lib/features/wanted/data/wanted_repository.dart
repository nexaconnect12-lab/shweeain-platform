import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/api/api_client.dart';
import 'wanted_models.dart';

/// Room Wanted and roommate ads (Core.Api `/wanted/v1`, Phase 15). Every call but [lifestyleOptions] needs the
/// access token: ads are for signed-in users only.
abstract interface class WantedRepository {
  Future<List<LifestyleOption>> lifestyleOptions();

  Future<WantedPage> browse({Set<WantedKind> kinds = const {}, String? cursor});

  Future<WantedAd> load(String id);

  /// Requests that one of the advertiser's own live listings fits.
  Future<List<WantedAd>> matching(String listingId);

  Future<List<MyWantedAd>> mine();

  Future<MyWantedAd> loadMine(String id);

  Future<MyWantedAd> post(WantedInput input);

  /// Fails with `wanted.concurrent_change` when [version] is not the stored one. Returns the ad and whether the
  /// change waits for a moderator.
  Future<(MyWantedAd, bool)> edit(String id, int version, WantedInput input);

  Future<MyWantedAd> command(String id, WantedCommand command);

  /// A new validity with a confirmed move-in date (not needed for an existing tenant's ad).
  Future<MyWantedAd> repost(String id, {DateTime? moveIn});

  Future<void> delete(String id);
}

class HttpWantedRepository implements WantedRepository {
  HttpWantedRepository(this._api);

  final ApiClient _api;

  static const _base = '/wanted/v1';
  static const _mine = '$_base/my-requests';

  /// Core.Api's `Wanted:BatchLimit`.
  static const _batchLimit = 50;

  @override
  Future<List<LifestyleOption>> lifestyleOptions() async {
    final json = await _api.getJson('$_base/lifestyle-options');
    return _parse(
      () => [for (final item in json['items']! as List) LifestyleOption.fromJson(item! as Map<String, Object?>)],
    );
  }

  @override
  Future<WantedPage> browse({Set<WantedKind> kinds = const {}, String? cursor}) async {
    final json = await _api.getJson(
      '$_base/requests',
      query: {if (kinds.isNotEmpty) 'kind': kinds.map((k) => k.apiValue).join(','), 'cursor': ?cursor},
      authenticated: true,
    );
    return _parse(
      () => WantedPage(
        items: [for (final item in json['items']! as List) WantedAd.fromJson(item! as Map<String, Object?>)],
        nextCursor: json['nextCursor'] as String?,
      ),
    );
  }

  @override
  Future<WantedAd> load(String id) async {
    final json = await _api.getJson('$_base/requests/${_id(id)}', authenticated: true);
    return _parse(() => WantedAd.fromJson(json));
  }

  /// Search finds the requests (ADR-0016: the search rules, Search.Api); Core returns them, in that order.
  @override
  Future<List<WantedAd>> matching(String listingId) async {
    final found = await _api.getJson('/search/v1/listings/${_id(listingId)}/wanted-matches', authenticated: true);
    final ids = _parse(() => [for (final id in found['requestIds']! as List) _id(id! as String)]);
    if (ids.isEmpty) {
      return const [];
    }

    final ads = <WantedAd>[];
    for (var i = 0; i < ids.length; i += _batchLimit) {
      final json = await _api.getJson(
        '$_base/requests/batch',
        query: {'ids': ids.skip(i).take(_batchLimit).join(',')},
        authenticated: true,
      );
      ads.addAll(
        _parse(() => [for (final item in json['items']! as List) WantedAd.fromJson(item! as Map<String, Object?>)]),
      );
    }

    return ads;
  }

  @override
  Future<List<MyWantedAd>> mine() async {
    final json = await _api.getJson(_mine, authenticated: true);
    return _parse(
      () => [for (final item in json['items']! as List) MyWantedAd.fromJson(item! as Map<String, Object?>)],
    );
  }

  @override
  Future<MyWantedAd> loadMine(String id) async {
    final json = await _api.getJson('$_mine/${_id(id)}', authenticated: true);
    return _parse(() => MyWantedAd.fromJson(json));
  }

  @override
  Future<MyWantedAd> post(WantedInput input) async {
    final json = await _api.postJson(_mine, input.toJson(), authenticated: true);
    return _parse(() => MyWantedAd.fromJson(json));
  }

  @override
  Future<(MyWantedAd, bool)> edit(String id, int version, WantedInput input) async {
    final json = await _api.putJson('$_mine/${_id(id)}', {...input.toJson(), 'version': version}, authenticated: true);
    return _parse(() => (MyWantedAd.fromJson(json['ad']! as Map<String, Object?>), json['heldForReview']! as bool));
  }

  @override
  Future<MyWantedAd> command(String id, WantedCommand command) async {
    final json = await _api.postJson('$_mine/${_id(id)}/${command.path}', null, authenticated: true);
    return _parse(() => MyWantedAd.fromJson(json));
  }

  @override
  Future<MyWantedAd> repost(String id, {DateTime? moveIn}) async {
    final json = await _api.postJson('$_mine/${_id(id)}/repost', {
      if (moveIn != null) 'moveIn': apiDate(moveIn),
    }, authenticated: true);
    return _parse(() => MyWantedAd.fromJson(json));
  }

  @override
  Future<void> delete(String id) => _api.delete('$_mine/${_id(id)}', authenticated: true);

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

final wantedRepositoryProvider = Provider<WantedRepository>(
  (ref) => HttpWantedRepository(ref.watch(apiClientProvider)),
);
