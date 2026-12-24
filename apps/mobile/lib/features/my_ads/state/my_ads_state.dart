import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/api/api_client.dart';
import '../../../core/auth/auth_controller.dart';
import '../../post/data/post_models.dart';
import '../../post/state/post_state.dart';
import '../data/my_ads_models.dart';
import '../data/my_ads_repository.dart';

/// The signed-in advertiser's listings, most recently changed first; empty when signed out.
final myAdsProvider = FutureProvider.autoDispose<List<MyListing>>((ref) async {
  final signedIn = ref.watch(authControllerProvider.select((s) => s.signedIn));
  return signedIn ? ref.watch(myAdsRepositoryProvider).list() : const [];
});

/// One listing with its document (the manage screen reads its summary from here).
final myAdProvider = FutureProvider.autoDispose.family<MyListingDetail, String>(
  (ref, id) => ref.watch(myAdsRepositoryProvider).load(id),
);

final myAdStatsProvider = FutureProvider.autoDispose.family<ListingStats, String>(
  (ref, id) => ref.watch(myAdsRepositoryProvider).stats(id),
);

final myAdHistoryProvider = FutureProvider.autoDispose.family<List<ListingHistoryItem>, String>(
  (ref, id) => ref.watch(myAdsRepositoryProvider).history(id),
);

/// Reloads everything shown about [id] after a change.
void refreshMyAd(WidgetRef ref, String id) {
  ref
    ..invalidate(myAdsProvider)
    ..invalidate(myAdProvider(id))
    ..invalidate(myAdHistoryProvider(id));
}

/// A published listing edited with the wizard's screens (Phase 14). Unlike a draft nothing is saved while the user
/// types: [flush] (the Save button) sends every change at once, because each save of a live listing goes public or to
/// review. Removed photos stay on the server until the clean-up finds them unused.
class ListingEditor extends DraftEditor {
  ListingEditor(super.draftId);

  /// The answer to the last successful save.
  MyListingEdit? lastEdit;

  /// The error of the last failed save, to show its reason.
  Object? lastError;

  MyAdsRepository get _ads => ref.read(myAdsRepositoryProvider);

  @override
  bool get autosave => false;

  @override
  Future<Draft> loadDocument() async {
    final detail = await _ads.load(draftId);
    return Draft(
      id: detail.listing.id,
      version: detail.listing.version,
      data: detail.data,
      updatedAt: detail.listing.updatedAt,
    );
  }

  @override
  Future<Draft> saveDocument(DraftEditorState sent) async {
    try {
      final edit = await _ads.edit(sent.id, sent.version, sent.data);
      lastEdit = edit;
      lastError = null;
      return Draft(
        id: edit.detail.listing.id,
        version: edit.detail.listing.version,
        data: edit.detail.data,
        updatedAt: edit.detail.listing.updatedAt,
      );
    } on Exception catch (e) {
      lastError = e;
      rethrow;
    }
  }

  @override
  Future<void> removePhoto(String id) async => edit((data) => data.set('photoIds', data.photoIds..remove(id)));

  @override
  Future<DraftCheck> check() => throw const ApiException(ApiFailure.invalid);

  @override
  Future<PublishResult> publish() => throw const ApiException(ApiFailure.invalid);
}

final listingEditorProvider = AsyncNotifierProvider.autoDispose.family<ListingEditor, DraftEditorState, String>(
  ListingEditor.new,
);
