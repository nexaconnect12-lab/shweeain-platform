import '../../../core/api/api_client.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../post/ui/post_labels.dart';

abstract final class MyAdsLabels {
  static String state(AppLocalizations l10n, String state) => switch (state) {
    'active' => l10n.adStateActive,
    'pending_review' => l10n.adStatePendingReview,
    'paused' => l10n.adStatePaused,
    'rented' => l10n.adStateRented,
    'expired' => l10n.adStateExpired,
    'archived' => l10n.adStateArchived,
    'rejected' => l10n.adStateRejected,
    'removed' => l10n.adStateRemoved,
    _ => state,
  };

  /// What happened, for the history list (FR-LST-10). Unknown actions show nothing rather than a code.
  static String? action(AppLocalizations l10n, String action) => switch (action) {
    'submitted' => l10n.historySubmitted,
    'approved' => l10n.historyApproved,
    'rejected' => l10n.historyRejected,
    'edited' => l10n.historyEdited,
    'held_for_review' => l10n.historyHeldForReview,
    'resubmitted' => l10n.historyResubmitted,
    'paused' => l10n.historyPaused,
    'paused_without_answer' => l10n.historyPausedWithoutAnswer,
    'resumed' => l10n.historyResumed,
    'marked_rented' => l10n.historyMarkedRented,
    'expired' => l10n.historyExpired,
    'reposted' => l10n.historyReposted,
    'availability_confirmed' => l10n.historyAvailabilityConfirmed,
    'archived' => l10n.historyArchived,
    'removed' => l10n.historyRemoved,
    'restored' => l10n.historyRestored,
    'deleted' => l10n.historyDeleted,
    _ => null,
  };

  static String? change(AppLocalizations l10n, String change) => switch (change) {
    'text' => l10n.historyChangeText,
    'photos' => l10n.historyChangePhotos,
    'contact' => l10n.historyChangeContact,
    'price' => l10n.historyChangePrice,
    'availability' => l10n.historyChangeAvailability,
    'details' => l10n.historyChangeDetails,
    _ => null,
  };

  static String error(AppLocalizations l10n, Object? error) => switch (error) {
    ApiException(code: 'listing.invalid_state' || 'listing.expired' || 'listing.not_found') => l10n.adInvalidState,
    ApiException(code: 'listing.repost_cooldown') => l10n.adRepostTooSoon,
    ApiException(code: 'listing.offer_already_live') => l10n.adOfferAlreadyLive,
    ApiException(code: 'listing.offer_identity_locked') => l10n.editLockedMessage,
    ApiException(code: 'listing.title_required') => l10n.adTitleRequired,
    ApiException(code: 'listing.contact_required') => l10n.adContactRequired,
    ApiException(code: 'listing.concurrent_change') => l10n.editConflict,
    final Object e => PostLabels.error(l10n, e),
    null => l10n.actionFailed,
  };
}
