import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/api/api_client.dart';
import 'advertiser_models.dart';

/// The signed-in user's advertiser profile (Core.Api `/profile/v1/me/advertiser`, `/contacts`). Every call carries the
/// access token; screens and tests depend on this interface, never on HTTP.
abstract interface class AdvertiserRepository {
  /// Null until the user has chosen an advertiser type.
  Future<AdvertiserProfile?> profile();

  Future<AdvertiserProfile> setUp(AdvertiserType type, {String? ceaNumber});

  Future<DeclarationSet> currentDeclarations();

  Future<AdvertiserProfile> acceptDeclarations(int version);

  Future<ContactChannel> addContact(ContactKind kind, String value, {required bool showOnListings});

  Future<ContactChannel> setShowOnListings(String contactId, {required bool show});

  Future<void> removeContact(String contactId);

  /// Sends a one-time code to the contact. The response never contains the code.
  Future<VerificationStarted> sendCode(String contactId);

  Future<ContactChannel> confirmCode(String contactId, String code);

  /// A new code for the WhatsApp message that confirms the number.
  Future<WhatsAppCheckStarted> startWhatsAppCheck(String contactId);
}

class HttpAdvertiserRepository implements AdvertiserRepository {
  HttpAdvertiserRepository(this._api);

  final ApiClient _api;

  static const _me = '/profile/v1/me';

  @override
  Future<AdvertiserProfile?> profile() async {
    try {
      final json = await _api.getJson('$_me/advertiser', authenticated: true);
      return _parse<AdvertiserProfile>(() => AdvertiserProfile.fromJson(json));
    } on ApiException catch (e) {
      if (e.failure == ApiFailure.notFound && e.code == 'profile.advertiser_required') {
        return null;
      }

      rethrow;
    }
  }

  @override
  Future<AdvertiserProfile> setUp(AdvertiserType type, {String? ceaNumber}) async {
    final json = await _api.putJson('$_me/advertiser', {
      'advertiserType': type.wire,
      if (type == AdvertiserType.agent) 'ceaNumber': ceaNumber,
    }, authenticated: true);
    return _parse(() => AdvertiserProfile.fromJson(json));
  }

  @override
  Future<DeclarationSet> currentDeclarations() async {
    final json = await _api.getJson('/profile/v1/declarations/current');
    return _parse(() => DeclarationSet.fromJson(json));
  }

  @override
  Future<AdvertiserProfile> acceptDeclarations(int version) async {
    final json = await _api.postJson('$_me/advertiser/declarations', {'version': version}, authenticated: true);
    return _parse(() => AdvertiserProfile.fromJson(json));
  }

  @override
  Future<ContactChannel> addContact(ContactKind kind, String value, {required bool showOnListings}) async {
    final json = await _api.postJson('$_me/contacts', {
      'kind': kind.wire,
      'value': value,
      'showOnListings': showOnListings,
    }, authenticated: true);
    return _parse(() => ContactChannel.fromJson(json));
  }

  @override
  Future<ContactChannel> setShowOnListings(String contactId, {required bool show}) async {
    final json = await _api.patchJson('$_me/contacts/${_id(contactId)}', {'showOnListings': show}, authenticated: true);
    return _parse(() => ContactChannel.fromJson(json));
  }

  @override
  Future<void> removeContact(String contactId) async {
    await _api.delete('$_me/contacts/${_id(contactId)}', authenticated: true);
  }

  @override
  Future<VerificationStarted> sendCode(String contactId) async {
    final json = await _api.postJson('$_me/contacts/${_id(contactId)}/verification', null, authenticated: true);
    return _parse(() => VerificationStarted.fromJson(json));
  }

  @override
  Future<ContactChannel> confirmCode(String contactId, String code) async {
    final json = await _api.postJson('$_me/contacts/${_id(contactId)}/verification/confirm', {
      'code': code,
    }, authenticated: true);
    return _parse(() => ContactChannel.fromJson(json));
  }

  @override
  Future<WhatsAppCheckStarted> startWhatsAppCheck(String contactId) async {
    final json = await _api.postJson('$_me/contacts/${_id(contactId)}/whatsapp-check', null, authenticated: true);
    return _parse(() => WhatsAppCheckStarted.fromJson(json));
  }

  /// IDs come from the API, but are still checked before they become part of a path.
  static final _uuid = RegExp(r'^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$');

  static String _id(String id) => _uuid.hasMatch(id) ? id : throw const ApiException(ApiFailure.invalid);

  /// A response the app cannot read is a server failure, never a guessed value.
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

final advertiserRepositoryProvider = Provider<AdvertiserRepository>(
  (ref) => HttpAdvertiserRepository(ref.watch(apiClientProvider)),
);
