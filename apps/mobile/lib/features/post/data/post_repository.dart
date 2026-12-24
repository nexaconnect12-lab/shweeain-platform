import 'dart:typed_data';

import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/api/api_client.dart';
import 'post_models.dart';

/// Drafts, photos and publishing (Core.Api `/listings/v1/drafts`, `/media/v1/photos`, Phase 13). Every call but the
/// postal lookup carries the access token; screens and tests depend on this interface, never on HTTP.
abstract interface class PostRepository {
  Future<List<DraftSummary>> drafts();

  Future<Draft> create(DraftData data);

  Future<Draft> load(String id);

  /// Saves the whole document; fails with `listing.draft_version_conflict` when [version] is not the stored one.
  Future<Draft> save(String id, int version, DraftData data);

  Future<void> delete(String id);

  Future<DraftCheck> check(String id);

  Future<PublishResult> publish(String id, int version);

  /// Uploads a photo (JPEG, PNG or WebP). The server re-encodes it and removes all metadata.
  Future<UploadedPhoto> upload(Uint8List bytes, String contentType);

  Future<void> deletePhoto(String id);

  /// A small version of the user's own photo (private until a live listing shows it).
  Future<Uint8List> thumbnail(String id);

  /// Null when the postal code is not known.
  Future<PostalAddress?> lookUpPostalCode(String code);
}

class HttpPostRepository implements PostRepository {
  HttpPostRepository(this._api);

  final ApiClient _api;

  static const _drafts = '/listings/v1/drafts';

  @override
  Future<List<DraftSummary>> drafts() async {
    final json = await _api.getJson(_drafts, authenticated: true);
    return _parse(
      () => [for (final item in json['items']! as List) DraftSummary.fromJson(item as Map<String, Object?>)],
    );
  }

  @override
  Future<Draft> create(DraftData data) async {
    final json = await _api.postJson(_drafts, {'data': data.toJson()}, authenticated: true);
    return _parse(() => Draft.fromJson(json));
  }

  @override
  Future<Draft> load(String id) async {
    final json = await _api.getJson('$_drafts/${_id(id)}', authenticated: true);
    return _parse(() => Draft.fromJson(json));
  }

  @override
  Future<Draft> save(String id, int version, DraftData data) async {
    final json = await _api.putJson('$_drafts/${_id(id)}', {
      'version': version,
      'data': data.toJson(),
    }, authenticated: true);
    return _parse(() => Draft.fromJson(json));
  }

  @override
  Future<void> delete(String id) => _api.delete('$_drafts/${_id(id)}', authenticated: true);

  @override
  Future<DraftCheck> check(String id) async {
    final json = await _api.postJson('$_drafts/${_id(id)}/check', null, authenticated: true);
    return _parse(() => DraftCheck.fromJson(json));
  }

  @override
  Future<PublishResult> publish(String id, int version) async {
    final json = await _api.postJson('$_drafts/${_id(id)}/publish', {'version': version}, authenticated: true);
    return _parse(() => PublishResult.fromJson(json));
  }

  @override
  Future<UploadedPhoto> upload(Uint8List bytes, String contentType) async {
    final json = await _api.postBytes('/media/v1/photos', bytes, contentType, authenticated: true);
    return _parse(() => UploadedPhoto.fromJson(json));
  }

  @override
  Future<void> deletePhoto(String id) => _api.delete('/media/v1/photos/${_id(id)}', authenticated: true);

  @override
  Future<Uint8List> thumbnail(String id) => _api.getBytes('/media/v1/photos/${_id(id)}/thumb', authenticated: true);

  @override
  Future<PostalAddress?> lookUpPostalCode(String code) async {
    try {
      final json = await _api.getJson('/location/v1/postal-codes/${Uri.encodeComponent(code)}', authenticated: true);
      return _parse<PostalAddress>(() => PostalAddress.fromJson(json));
    } on ApiException catch (e) {
      if (e.failure == ApiFailure.notFound) {
        return null;
      }

      rethrow;
    }
  }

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

final postRepositoryProvider = Provider<PostRepository>((ref) => HttpPostRepository(ref.watch(apiClientProvider)));
