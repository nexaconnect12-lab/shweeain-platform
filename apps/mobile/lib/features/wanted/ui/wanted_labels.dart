import '../../../core/api/api_client.dart';
import '../../../core/format/formatters.dart';
import '../../../core/widgets/price_label.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../post/ui/post_labels.dart';
import '../../search/ui/search_labels.dart';
import '../data/wanted_models.dart';

abstract final class WantedLabels {
  /// The owner's view: an ad a moderator removed is not one the owner archived.
  static String ownState(AppLocalizations l10n, MyWantedAd mine) =>
      mine.removedAt == null ? state(l10n, mine.state) : l10n.adStateRemoved;

  static String kind(AppLocalizations l10n, WantedKind kind) => switch (kind) {
    WantedKind.roomWanted => l10n.wantedKindRoomWanted,
    WantedKind.roommateWanted => l10n.wantedKindRoommateWanted,
    WantedKind.existingTenantSeeking => l10n.wantedKindExistingTenant,
    WantedKind.groupSeeking => l10n.wantedKindGroup,
  };

  static String kindHint(AppLocalizations l10n, WantedKind kind) => switch (kind) {
    WantedKind.roomWanted => l10n.wantedKindRoomWantedHint,
    WantedKind.roommateWanted => l10n.wantedKindRoommateWantedHint,
    WantedKind.existingTenantSeeking => l10n.wantedKindExistingTenantHint,
    WantedKind.groupSeeking => l10n.wantedKindGroupHint,
  };

  static String state(AppLocalizations l10n, String state) => switch (state) {
    'active' => l10n.adStateActive,
    'pending_review' => l10n.adStatePendingReview,
    'paused' => l10n.adStatePaused,
    'found' => l10n.wantedStateFound,
    'expired' => l10n.adStateExpired,
    'archived' => l10n.adStateArchived,
    'rejected' => l10n.adStateRejected,
    _ => state,
  };

  static String command(AppLocalizations l10n, WantedCommand command) => switch (command) {
    WantedCommand.pause => l10n.wantedPause,
    WantedCommand.resume => l10n.wantedResume,
    WantedCommand.markFound => l10n.wantedMarkFound,
    WantedCommand.archive => l10n.wantedArchive,
    WantedCommand.resubmit => l10n.wantedResubmit,
  };

  static String channel(AppLocalizations l10n, String channel) => switch (channel) {
    'in_app_chat' => l10n.contactInAppChat,
    'phone' => l10n.contactKindPhone,
    'whatsapp' => 'WhatsApp',
    'telegram' => 'Telegram',
    _ => 'Viber',
  };

  static String basis(AppLocalizations l10n, PriceBasis basis) => switch (basis) {
    PriceBasis.perPerson => l10n.basisPerPerson,
    PriceBasis.perBed => l10n.basisPerBed,
    PriceBasis.perRoom => l10n.basisPerRoom,
    PriceBasis.perProperty => l10n.basisPerProperty,
  };

  /// "Up to S$900 per person".
  static String budget(AppLocalizations l10n, WantedCriteria c) =>
      l10n.wantedBudgetUpTo(Formatters.money(c.budgetMax, currency: c.currency), basis(l10n, c.basis));

  static String distance(AppLocalizations l10n, int? meters) =>
      meters == null ? l10n.wantedDistanceDefault : SearchLabels.distance(l10n, meters);

  static String people(AppLocalizations l10n, int count) => l10n.wantedPeople(count);

  /// Why a request waits for a moderator: the listing reasons plus protected-attribute words (T-15).
  static String? reviewReason(AppLocalizations l10n, String reason) => reason == 'protected_attribute_in_text'
      ? l10n.wantedReviewProtectedAttribute
      : PostLabels.reviewReason(l10n, reason);

  static String error(AppLocalizations l10n, Object? error) => switch (error) {
    ApiException(code: 'wanted.invalid_state' || 'wanted.not_found') => l10n.adInvalidState,
    ApiException(code: 'wanted.repost_cooldown') => l10n.adRepostTooSoon,
    ApiException(code: 'wanted.concurrent_change') => l10n.editConflict,
    ApiException(code: 'wanted.open_ads_limit') => l10n.wantedOpenAdsLimit,
    ApiException(code: 'wanted.email_unverified') => l10n.wantedEmailUnverified,
    ApiException(code: 'wanted.account_closing') => l10n.wantedAccountClosing,
    ApiException(code: 'wanted.listing_invalid' || 'wanted.listing_required' || 'wanted.listing_not_found') =>
      l10n.wantedListingInvalid,
    ApiException(code: 'wanted.move_in_out_of_range' || 'wanted.move_in_required') => l10n.wantedMoveInInvalid,
    ApiException(code: 'wanted.description_required') => l10n.wantedDescriptionRequired,
    ApiException(code: 'wanted.contact_required') => l10n.adContactRequired,
    ApiException(code: 'wanted.budget_invalid') => l10n.wantedBudgetInvalid,
    ApiException(code: 'wanted.description_my_invalid') => l10n.wantedDescriptionMyInvalid,
    ApiException(code: 'wanted.description_too_long') => l10n.wantedDescriptionTooLong,
    ApiException(code: 'wanted.description_invalid') => l10n.wantedDescriptionInvalid,
    ApiException(
      code: 'wanted.station_invalid' ||
          'wanted.line_invalid' ||
          'wanted.too_many_stations' ||
          'wanted.too_many_lines' ||
          'wanted.distance_invalid',
    ) =>
      l10n.wantedStationsInvalid,
    ApiException(code: termsRequiredCode) => l10n.termsRequiredMessage,
    ApiException(code: 'wanted.lifestyle_invalid') => l10n.wantedLifestyleInvalid,
    ApiException(code: 'wanted.area_invalid' || 'wanted.too_many_areas') => l10n.wantedAreasInvalid,
    ApiException(code: 'wanted.amenities_invalid') => l10n.problemAmenityRetired,
    ApiException(code: 'wanted.group_size_invalid') => l10n.wantedGroupSizeInvalid,
    ApiException(code: 'wanted.kind_locked' || 'wanted.validation_failed') => l10n.wantedCheckFields,
    ApiException(failure: ApiFailure.offline || ApiFailure.timeout) => l10n.errorOfflineMessage,
    ApiException(failure: ApiFailure.unauthorized) => l10n.sessionEnded,
    ApiException(failure: ApiFailure.rateLimited) => l10n.tooManyRequests,
    _ => l10n.actionFailed,
  };
}
