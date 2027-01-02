import '../../../core/api/api_client.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../data/post_models.dart';
import '../data/required_answers.dart';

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
    if (f.startsWith('property') || f.startsWith('offer.floor')) return WizardStep.property;
    if (f.startsWith('rooms')) return WizardStep.rooms;
    if (f.startsWith('offer.availableFrom') ||
        f.startsWith('offer.minLease') ||
        f.startsWith('offer.maxLease') ||
        f.startsWith('offer.maxOccupancy') ||
        f.startsWith('offer.currentOccupants') ||
        f.startsWith('offer.forGender') ||
        f.startsWith('offer.couples') ||
        f.startsWith('offer.aircon') ||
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
  /// The question a problem is about, as a path in the draft (`rooms.0.roomType`); null when it is about none.
  static String? questionOf(DraftProblem problem) {
    final field = problem.field;
    if (field != null) {
      final path = field
          .replaceFirst(RegExp(r'^data\.'), '')
          .replaceAllMapped(RegExp(r'\[(\d+)\]'), (m) => '.${m.group(1)}');
      return switch (path) {
        'offer.deposit' || 'offer.deposit.amount' => 'offer.deposit.months',
        'text.titleMy' || 'text.titleEn' => 'text',
        _ => path,
      };
    }

    return switch (problem.code) {
      'listing.owner_staying_required' => 'property.ownerStaying',
      'listing.other_occupants_invalid' => 'property.otherOccupants',
      'listing.rooms_required' || 'listing.too_many_rooms' => 'rooms',
      'listing.rooms_arrangement_mismatch' => 'offer.roomIndexes',
      'listing.price_basis_invalid' => 'offer.priceBasis',
      'listing.price_invalid' => 'offer.priceAmount',
      'listing.deposit_invalid' => 'offer.deposit.months',
      'listing.agent_fee_invalid' => 'offer.agentFee.amount',
      'listing.utilities_invalid' => 'offer.utilities.amount',
      'listing.min_lease_required' ||
      'listing.min_lease_too_short' ||
      'listing.lease_invalid' => 'offer.minLeaseMonths',
      'listing.occupancy_invalid' ||
      'listing.occupancy_exceeds_rooms' ||
      'listing.occupancy_cap_exceeded' => 'offer.maxOccupancy',
      'listing.contact_required' => 'contactChannels',
      _ => null,
    };
  }

  /// The words of a question in the wizard.
  static String? question(AppLocalizations l10n, String? path) => switch (path) {
    'postalCode' => l10n.postalCodeLabel,
    'unitNumber' => l10n.unitNumberLabel,
    'property.propertyType' => l10n.propertyTypeLabel,
    'property.ownerStaying' => l10n.ownerStayingLabel,
    'property.otherOccupants' => l10n.otherOccupantsLabel,
    'rooms' => l10n.requiredRoom,
    'offer.arrangement' => l10n.arrangementLabel,
    'offer.roomIndexes' => l10n.offerRoomsLabel,
    'offer.priceAmount' => l10n.rentLabel,
    'offer.priceBasis' => l10n.requiredBasis,
    'offer.deposit.months' => l10n.depositMonthsLabel,
    'offer.agentFee.amount' => l10n.agentFeeAmountLabel,
    'offer.utilities.amount' => l10n.utilitiesAmountLabel,
    'offer.availableFrom' => l10n.availableFromLabel,
    'offer.minLeaseMonths' || 'offer.maxLeaseMonths' => l10n.leaseLabel,
    'offer.maxOccupancy' || 'offer.currentOccupants' => l10n.occupancyLabel,
    'text' => l10n.requiredTitle,
    'contactChannels' => l10n.contactChannelsLabel,
    final String p when p.endsWith('.roomType') => l10n.roomTypeLabel,
    final String p when p.endsWith('.maxOccupancy') => l10n.roomMaxOccupancyLabel,
    _ => null,
  };

  /// The check's problems without repeats: which rooms an offer covers can be answered only once there are rooms and
  /// the kind of offer is chosen, and those are listed themselves. The server looks at some rules only when nothing is
  /// missing; the open questions of [data] are added, so everything is listed at once.
  static List<DraftProblem> shown(List<DraftProblem> found, DraftData data) {
    final questions = {for (final p in found) questionOf(p)};
    final problems = [
      ...found,
      if (found.any((p) => p.code == 'listing.field_required'))
        for (final MapEntry(key: path, value: answered) in RequiredAnswers.of(data).entries)
          if (!answered && questions.add(path)) DraftProblem(code: 'listing.field_required', message: '', field: path),
    ]..sort((a, b) => WizardStepLabels.forField(questionOf(a)).index - WizardStepLabels.forField(questionOf(b)).index);
    final early = questions.contains('rooms') || questions.contains('offer.arrangement');
    return [
      for (final p in problems)
        if (!early || questionOf(p) != 'offer.roomIndexes') p,
    ];
  }

  /// Why a listing waits for a moderator. Compliance notes (occupancy rules not yet known, for example) are not
  /// reasons to hold it and are not shown as such.
  static String? reviewReason(AppLocalizations l10n, String reason) => switch (reason) {
    'contact_details_in_text' => l10n.reviewContactInText,
    'link_in_text' => l10n.reviewLinkInText,
    'unit_number_in_text' => l10n.reviewUnitInText,
    'offensive_word_in_text' => l10n.reviewOffensiveWord,
    'name_in_text' => l10n.reviewNameInText,
    'possible_duplicate' => l10n.reviewDuplicate,
    'first_listing' => l10n.reviewFirstListing,
    'review_all' => l10n.reviewAll,
    _ => null,
  };

  /// The app's own words for the check's problems; the API's English message otherwise.
  static String problem(AppLocalizations l10n, DraftProblem problem) => switch (problem.code) {
    'listing.field_required' =>
      question(l10n, questionOf(problem)) ??
          l10n.problemFieldRequired(WizardStepLabels.forField(problem.field).title(l10n)),
    DraftProblem.refused => l10n.problemAnswerRefused,
    'listing.price_basis_invalid' => l10n.problemPriceBasis,
    'listing.deposit_invalid' => l10n.problemDeposit,
    'listing.agent_fee_invalid' => l10n.problemAgentFee,
    'listing.min_lease_required' || 'listing.min_lease_too_short' => l10n.problemMinLease,
    'listing.photo_not_found' => l10n.problemPhotoMissing,
    'listing.photos_invalid' => l10n.problemTooManyPhotos,
    'listing.postal_code_not_found' => l10n.postalNotFound,
    'listing.address_service_unavailable' => l10n.postalUnavailable,
    'listing.advertiser_required' ||
    'listing.declarations_required' ||
    'listing.advertiser_suspended' => l10n.problemAdvertiserNotReady,
    'listing.amenities_invalid' => l10n.problemAmenityRetired,
    'listing.owner_staying_required' => l10n.problemOwnerStayingRequired,
    _ => problem.message,
  };

  static String error(AppLocalizations l10n, Object error) {
    if (error is! ApiException) {
      return l10n.actionFailed;
    }

    return switch (error.code) {
      termsRequiredCode => l10n.termsRequiredMessage,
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
