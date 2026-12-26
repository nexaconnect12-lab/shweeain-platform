import '../../../core/api/api_client.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../data/post_models.dart';

/// The wizard's steps, in order. Problems found by the check lead back to the step of their field.
enum WizardStep { location, property, rooms, offer, moveIn, amenities, photos, text, contact, preview }

extension WizardStepLabels on WizardStep {
  String title(AppLocalizations l10n) => switch (this) {
    WizardStep.location => l10n.wizardStepLocation,
    WizardStep.property => l10n.wizardStepProperty,
    WizardStep.rooms => l10n.wizardStepRooms,
    WizardStep.offer => l10n.wizardStepOffer,
    WizardStep.moveIn => l10n.wizardStepMoveIn,
    WizardStep.amenities => l10n.wizardStepAmenities,
    WizardStep.photos => l10n.wizardStepPhotos,
    WizardStep.text => l10n.wizardStepText,
    WizardStep.contact => l10n.wizardStepContact,
    WizardStep.preview => l10n.wizardStepPreview,
  };

  /// The step that asks for [field] (a path in the draft such as `offer.priceAmount`).
  static WizardStep forField(String? field) {
    final f = field ?? '';
    if (f.startsWith('property')) return WizardStep.property;
    if (f.startsWith('rooms')) return WizardStep.rooms;
    if (f.startsWith('offer.availableFrom') ||
        f.startsWith('offer.minLease') ||
        f.startsWith('offer.maxLease') ||
        f.startsWith('offer.maxOccupancy') ||
        f.startsWith('offer.currentOccupants') ||
        f.startsWith('offer.cooking') ||
        f.startsWith('offer.smoking') ||
        f.startsWith('offer.visitors') ||
        f.startsWith('offer.pets')) {
      return WizardStep.moveIn;
    }
    if (f.startsWith('offer.amenityIds')) return WizardStep.amenities;
    if (f.startsWith('offer')) return WizardStep.offer;
    if (f.startsWith('photo')) return WizardStep.photos;
    if (f.startsWith('text')) return WizardStep.text;
    if (f.startsWith('contact')) return WizardStep.contact;
    if (f.startsWith('countryCode') || f.startsWith('postalCode') || f.startsWith('unitNumber')) {
      return WizardStep.location;
    }
    return WizardStep.preview;
  }
}

abstract final class PostLabels {
  /// Why a listing waits for a moderator. Compliance notes (occupancy rules not yet known, for example) are not
  /// reasons to hold it and are not shown as such.
  static String? reviewReason(AppLocalizations l10n, String reason) => switch (reason) {
    'contact_details_in_text' => l10n.reviewContactInText,
    'link_in_text' => l10n.reviewLinkInText,
    'unit_number_in_text' => l10n.reviewUnitInText,
    'possible_duplicate' => l10n.reviewDuplicate,
    'first_listing' => l10n.reviewFirstListing,
    'review_all' => l10n.reviewAll,
    _ => null,
  };

  /// The app's own words for the check's problems; the API's English message otherwise.
  static String problem(AppLocalizations l10n, DraftProblem problem) => switch (problem.code) {
    'listing.field_required' => l10n.problemFieldRequired(WizardStepLabels.forField(problem.field).title(l10n)),
    'listing.photo_not_found' => l10n.problemPhotoMissing,
    'listing.photos_invalid' => l10n.problemTooManyPhotos,
    'listing.postal_code_not_found' => l10n.postalNotFound,
    'listing.address_service_unavailable' => l10n.postalUnavailable,
    'listing.advertiser_required' ||
    'listing.declarations_required' ||
    'listing.advertiser_suspended' => l10n.problemAdvertiserNotReady,
    'listing.amenities_invalid' => l10n.problemAmenityRetired,
    'listing.hdb_owner_must_stay' => l10n.problemHdbOwnerMustStay,
    _ => problem.message,
  };

  static String error(AppLocalizations l10n, Object error) {
    if (error is! ApiException) {
      return l10n.actionFailed;
    }

    return switch (error.code) {
      'listing.draft_limit' => l10n.draftLimit,
      'listing.draft_version_conflict' || 'listing.draft_not_saved' => l10n.draftConflict,
      'listing.advertiser_required' => l10n.problemAdvertiserNotReady,
      'listing.publish_blocked' => l10n.publishBlocked,
      'location.address_service_unavailable' => l10n.postalUnavailable,
      'media.photo_limit' => l10n.photoLimit,
      'media.too_large' || 'media.image_too_large' => l10n.photoTooLarge,
      'media.image_too_small' => l10n.photoTooSmall,
      'media.unsupported_image' || 'media.unsupported_type' => l10n.photoUnsupported,
      'media.storage_unavailable' => l10n.photoStorageUnavailable,
      _ => switch (error.failure) {
        ApiFailure.offline || ApiFailure.timeout => l10n.errorOfflineMessage,
        ApiFailure.unauthorized => l10n.sessionEnded,
        ApiFailure.rateLimited => l10n.tooManyRequests,
        _ => l10n.actionFailed,
      },
    };
  }
}
