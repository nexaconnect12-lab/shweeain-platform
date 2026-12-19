import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/auth/auth_controller.dart';
import '../data/advertiser_models.dart';
import '../data/advertiser_repository.dart';

/// The signed-in user's advertiser profile: null when signed out or before an advertiser type was chosen. Reloads
/// when the user signs in or out. Commands update it from the server's answer, never from a local guess.
class AdvertiserController extends AsyncNotifier<AdvertiserProfile?> {
  AdvertiserRepository get _repository => ref.read(advertiserRepositoryProvider);

  @override
  Future<AdvertiserProfile?> build() async {
    final signedIn = ref.watch(authControllerProvider.select((s) => s.signedIn));
    if (!signedIn) {
      return null;
    }

    return _repository.profile();
  }

  /// Sets the answer only if the session is still the one the command started under: after a sign-out meanwhile,
  /// the previous user's profile must not reappear.
  Future<void> _apply(Future<AdvertiserProfile?> Function() command) async {
    final auth = ref.read(authControllerProvider.notifier);
    final session = auth.session;
    final profile = await command();
    if (ref.mounted && auth.isCurrent(session)) {
      state = AsyncData(profile);
    }
  }

  Future<void> setUp(AdvertiserType type, {String? ceaNumber}) =>
      _apply(() => _repository.setUp(type, ceaNumber: ceaNumber));

  Future<void> acceptDeclarations(int version) => _apply(() => _repository.acceptDeclarations(version));

  /// After a contact change: the badge and readiness are worked out by the server.
  Future<void> reload() => _apply(_repository.profile);

  Future<ContactChannel> addContact(ContactKind kind, String value, {required bool showOnListings}) async {
    final contact = await _repository.addContact(kind, value, showOnListings: showOnListings);
    await reload();
    return contact;
  }

  Future<void> setShowOnListings(String contactId, {required bool show}) async {
    await _repository.setShowOnListings(contactId, show: show);
    await reload();
  }

  Future<void> removeContact(String contactId) async {
    await _repository.removeContact(contactId);
    await reload();
  }

  Future<ContactChannel> confirmCode(String contactId, String code) async {
    final contact = await _repository.confirmCode(contactId, code);
    await reload();
    return contact;
  }
}

final advertiserControllerProvider = AsyncNotifierProvider<AdvertiserController, AdvertiserProfile?>(
  AdvertiserController.new,
);

/// The declarations in force, read fresh each time the page opens.
final currentDeclarationsProvider = FutureProvider.autoDispose<DeclarationSet>(
  (ref) => ref.watch(advertiserRepositoryProvider).currentDeclarations(),
);
