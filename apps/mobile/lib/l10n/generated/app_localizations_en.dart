// ignore: unused_import
import 'package:intl/intl.dart' as intl;

import 'app_localizations.dart';

// ignore_for_file: type=lint

/// The translations for English (`en`).
class AppLocalizationsEn extends AppLocalizations {
  AppLocalizationsEn([String locale = 'en']) : super(locale);

  @override
  String get appTitle => 'ShweEain';

  @override
  String get tabSearch => 'Search';

  @override
  String get tabSaved => 'Saved';

  @override
  String get tabPost => 'Post';

  @override
  String get tabMessages => 'Messages';

  @override
  String get tabAccount => 'Account';

  @override
  String get searchTitle => 'Find a room';

  @override
  String get savedTitle => 'Saved';

  @override
  String get postTitle => 'Post an ad';

  @override
  String get messagesTitle => 'Messages';

  @override
  String get accountTitle => 'Account';

  @override
  String get comingSoonTitle => 'Coming soon';

  @override
  String get comingSoonMessage => 'This part of the app is still being built.';

  @override
  String get languageTitle => 'Language';

  @override
  String get languageSystem => 'Same as the phone';

  @override
  String get languageEnglish => 'English';

  @override
  String get languageMyanmar => 'မြန်မာ';

  @override
  String get appearanceTitle => 'Appearance';

  @override
  String get appearanceSystem => 'Same as the phone';

  @override
  String get appearanceLight => 'Light';

  @override
  String get appearanceDark => 'Dark';

  @override
  String get galleryTitle => 'Design system';

  @override
  String get galleryOpen => 'Colours, text styles and components';

  @override
  String get galleryColours => 'Colours';

  @override
  String get galleryTypography => 'Text styles';

  @override
  String get galleryButtons => 'Buttons';

  @override
  String get galleryInputs => 'Inputs';

  @override
  String get galleryChips => 'Choices';

  @override
  String get galleryBadges => 'Verification badges';

  @override
  String get galleryPrices => 'Prices';

  @override
  String get galleryFacts => 'Facts';

  @override
  String get galleryDistances => 'Distances';

  @override
  String get galleryCards => 'Listing cards';

  @override
  String get galleryEmptyState => 'Empty state';

  @override
  String get galleryAdaptive => 'Platform controls';

  @override
  String get sampleSearchButton => 'Search rooms';

  @override
  String get sampleSaveButton => 'Save search';

  @override
  String get sampleResetButton => 'Reset filters';

  @override
  String get sampleBudgetLabel => 'Monthly budget (S\$)';

  @override
  String get sampleBudgetHelper => 'Prices are only compared with the same pricing basis.';

  @override
  String get sampleBudgetError => 'Enter a whole number, for example 900.';

  @override
  String get sampleCookingLabel => 'Cooking allowed';

  @override
  String get sampleDialogButton => 'Show dialog';

  @override
  String get sampleDialogTitle => 'Remove this saved search?';

  @override
  String get sampleDialogMessage => 'You can save it again at any time.';

  @override
  String get dialogCancel => 'Cancel';

  @override
  String get dialogRemove => 'Remove';

  @override
  String get factRoomType => 'Room type';

  @override
  String get factAvailableFrom => 'Available from';

  @override
  String get factCooking => 'Cooking';

  @override
  String get valueAllowed => 'Allowed';

  @override
  String get valueNotAllowed => 'Not allowed';

  @override
  String get notStated => 'Not stated';

  @override
  String get roomTypeMaster => 'Master room';

  @override
  String get roomTypeCommon => 'Common room';

  @override
  String pricePerMonth(String price) {
    return '$price / month';
  }

  @override
  String get basisPerPerson => 'per person';

  @override
  String get basisPerBed => 'per bed';

  @override
  String get basisPerRoom => 'whole room';

  @override
  String get basisPerProperty => 'whole unit';

  @override
  String priceSemantics(String price, String basis) {
    return '$price per month, $basis';
  }

  @override
  String distanceMeters(String meters) {
    return 'About $meters m (straight line)';
  }

  @override
  String distanceKilometres(String kilometres) {
    return 'About $kilometres km (straight line)';
  }

  @override
  String nearestStation(String station) {
    return 'Nearest MRT: $station';
  }

  @override
  String get badgePhoneVerified => 'Phone verified';

  @override
  String get badgeEmailVerified => 'Email verified';

  @override
  String get badgeIdentityVerified => 'Identity verified';

  @override
  String get badgeOwnershipVerified => 'Ownership verified';

  @override
  String get sampleListingComplete => 'Common room near Synthetic Harbourside';

  @override
  String get sampleListingSparse => 'Bed space in a shared room';

  @override
  String get notFoundTitle => 'Page not found';

  @override
  String get notFoundMessage => 'This link does not lead to a page of the app.';

  @override
  String get notFoundAction => 'Go to search';

  @override
  String get emptySampleTitle => 'No rooms match yet';

  @override
  String get emptySampleMessage => 'Try a longer distance or fewer filters.';

  @override
  String get searchAddStations => 'Add MRT stations or lines';

  @override
  String searchRemoveLocation(String name) {
    return 'Remove $name';
  }

  @override
  String searchDistanceAny(String km) {
    return 'Any (up to $km km)';
  }

  @override
  String searchDistanceMeters(String meters) {
    return 'Within $meters m';
  }

  @override
  String searchDistanceKilometres(String km) {
    return 'Within $km km';
  }

  @override
  String get searchDistanceNote => 'Straight-line distance from the station';

  @override
  String get searchFilters => 'Filters';

  @override
  String searchFiltersActive(int count) {
    return 'Filters ($count)';
  }

  @override
  String get searchSort => 'Sort';

  @override
  String get sortBestMatch => 'Best match';

  @override
  String get sortPriceAsc => 'Lowest price';

  @override
  String get sortPriceDesc => 'Highest price';

  @override
  String get sortLowestMoveIn => 'Lowest move-in cost';

  @override
  String get sortNearestMrt => 'Nearest MRT';

  @override
  String get sortLatest => 'Newest';

  @override
  String get sortNeedsStation => 'Choose a station first';

  @override
  String get searchEmptyTitle => 'No rooms match';

  @override
  String get searchEmptyMessage => 'Try fewer filters, more stations or a longer distance.';

  @override
  String get searchClearFilters => 'Clear filters';

  @override
  String get errorOfflineTitle => 'No connection';

  @override
  String get errorOfflineMessage => 'Check your internet connection and try again.';

  @override
  String get errorTimeoutMessage => 'The server took too long to answer. Try again.';

  @override
  String get errorServerTitle => 'Something went wrong';

  @override
  String get errorServerMessage => 'We could not load this. Try again in a moment.';

  @override
  String get errorRateLimitedMessage => 'Too many searches in a short time. Wait a minute, then try again.';

  @override
  String get errorInvalidMessage => 'The search could not run with these choices. Change the filters and try again.';

  @override
  String get errorNotConfiguredTitle => 'Search is not set up';

  @override
  String get errorNotConfiguredMessage => 'This build of the app has no server address.';

  @override
  String get tryAgain => 'Try again';

  @override
  String get loadMoreFailed => 'Could not load more rooms.';

  @override
  String get resultsEnd => 'That is all the rooms for this search.';

  @override
  String get stationPickerTitle => 'MRT stations and lines';

  @override
  String get stationSearchHint => 'Station name or code';

  @override
  String get stationSearchPrompt => 'Type a station name or code.';

  @override
  String get stationSearchEmpty => 'No stations found.';

  @override
  String get stationLinesTitle => 'Whole lines';

  @override
  String get stationSelectedTitle => 'Selected';

  @override
  String get stationInterchange => 'Interchange';

  @override
  String get stationPickerDone => 'Done';

  @override
  String stationLineLabel(String code) {
    return '$code line';
  }

  @override
  String get filtersUnknownNote => 'When you choose a value, listings that do not state it are not shown.';

  @override
  String get filterPrice => 'Monthly price';

  @override
  String get filterPriceBasisHelp => 'Prices are only compared with the same basis. Choose what the price covers.';

  @override
  String get filterPriceAny => 'Any price';

  @override
  String get filterPriceMin => 'Minimum';

  @override
  String get filterPriceMax => 'Maximum';

  @override
  String get filterWholeDollars => 'Whole amounts only, for example 900';

  @override
  String get filterMinAboveMax => 'The minimum is more than the maximum';

  @override
  String get filterMaxDeposit => 'Maximum deposit';

  @override
  String get filterNoAgentFee => 'No agent fee';

  @override
  String get filterArrangement => 'Rental arrangement';

  @override
  String get filterPropertyType => 'Property type';

  @override
  String get filterMoveIn => 'Move in by';

  @override
  String get filterMoveInAny => 'Any date';

  @override
  String get filterMoveInChoose => 'Choose a date';

  @override
  String get filtersReset => 'Reset';

  @override
  String filtersShowCount(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: 'Show $count rooms',
      one: 'Show 1 room',
      zero: 'No rooms match',
    );
    return '$_temp0';
  }

  @override
  String get filtersShow => 'Show rooms';

  @override
  String get roomTypeJunior => 'Junior room';

  @override
  String get roomTypeStudy => 'Study room';

  @override
  String get roomTypeStudio => 'Studio';

  @override
  String get roomTypeUtility => 'Utility room';

  @override
  String get roomTypeOther => 'Other room';

  @override
  String get arrangementWholeRoom => 'Whole room';

  @override
  String get arrangementSharedRoom => 'Shared room';

  @override
  String get arrangementBedSpace => 'Bed space';

  @override
  String get arrangementEntireProperty => 'Entire property';

  @override
  String get propertyHdb => 'HDB flat';

  @override
  String get propertyCondo => 'Condo';

  @override
  String get propertyApartment => 'Apartment';

  @override
  String get propertyLanded => 'Landed house';

  @override
  String get propertyShophouse => 'Shophouse';

  @override
  String get propertyOther => 'Other property';

  @override
  String get cookingFull => 'Full cooking';

  @override
  String get cookingLight => 'Light cooking';

  @override
  String get cookingNone => 'No cooking';

  @override
  String get valueRestricted => 'With limits';

  @override
  String get valueYes => 'Yes';

  @override
  String get valueNo => 'No';

  @override
  String get valueNone => 'None';

  @override
  String get bathroomAttached => 'Attached bathroom';

  @override
  String get bathroomShared => 'Shared bathroom';

  @override
  String get furnishingFull => 'Fully furnished';

  @override
  String get furnishingPartial => 'Partly furnished';

  @override
  String get furnishingNone => 'Unfurnished';

  @override
  String get bedSingle => 'Single bed';

  @override
  String get bedSuperSingle => 'Super single bed';

  @override
  String get bedQueen => 'Queen bed';

  @override
  String get bedKing => 'King bed';

  @override
  String get bedBunk => 'Bunk bed';

  @override
  String get bedNone => 'No bed';

  @override
  String flatRooms(int count) {
    return '$count-room flat';
  }

  @override
  String get flatExecutive => 'Executive flat';

  @override
  String get flatJumbo => 'Jumbo flat';

  @override
  String get badgeContactVerified => 'Contact verified';

  @override
  String get leaseTermsNotStated => 'Lease terms not stated';

  @override
  String get detailUntitled => 'Room for rent';

  @override
  String get detailShare => 'Share';

  @override
  String get detailContact => 'Contact the advertiser';

  @override
  String get detailContactSoon => 'Contacting advertisers is coming soon.';

  @override
  String get detailCosts => 'Costs';

  @override
  String get detailPlace => 'The place';

  @override
  String get detailRooms => 'Rooms';

  @override
  String get detailRules => 'House rules';

  @override
  String get detailAbout => 'About this place';

  @override
  String get detailLocation => 'Location';

  @override
  String get detailLocationNote => 'The advertiser shares the exact address when you contact them.';

  @override
  String get detailNoDescription => 'The advertiser did not write a description.';

  @override
  String get detailGoneTitle => 'This room is no longer available';

  @override
  String get detailGoneMessage => 'It may have been rented. Go back to see other rooms.';

  @override
  String get detailNotFoundTitle => 'Room not found';

  @override
  String get detailNotFoundMessage => 'This listing does not exist or is not public.';

  @override
  String get detailBack => 'Back to results';

  @override
  String detailRoomNumber(int number) {
    return 'Room $number';
  }

  @override
  String get factDeposit => 'Deposit';

  @override
  String depositAbout(String amount) {
    return 'About $amount';
  }

  @override
  String depositMonths(String months) {
    return '$months months of rent';
  }

  @override
  String get factAgentFee => 'Agent fee';

  @override
  String get factUtilities => 'Utilities';

  @override
  String get utilitiesIncluded => 'Included';

  @override
  String get utilitiesSeparate => 'Paid separately';

  @override
  String utilitiesSeparateAmount(String amount) {
    return 'About $amount a month, paid separately';
  }

  @override
  String get factLease => 'Lease';

  @override
  String leaseMin(int months) {
    String _temp0 = intl.Intl.pluralLogic(
      months,
      locale: localeName,
      other: 'At least $months months',
      one: 'At least 1 month',
    );
    return '$_temp0';
  }

  @override
  String leaseMax(int months) {
    String _temp0 = intl.Intl.pluralLogic(
      months,
      locale: localeName,
      other: 'Up to $months months',
      one: 'Up to 1 month',
    );
    return '$_temp0';
  }

  @override
  String leaseRange(int min, int max) {
    return '$min to $max months';
  }

  @override
  String get factOccupancy => 'People living there';

  @override
  String occupancyValue(int current, int max) {
    return '$current of $max';
  }

  @override
  String get factSpaces => 'Spaces available';

  @override
  String get factFlatType => 'Flat type';

  @override
  String get factFloorArea => 'Floor area';

  @override
  String floorAreaValue(String area) {
    return '$area sq m';
  }

  @override
  String get factOwnerStaying => 'Owner lives there';

  @override
  String get factBathroom => 'Bathroom';

  @override
  String get factBed => 'Bed';

  @override
  String get factFurnishing => 'Furnishing';

  @override
  String get factMaxOccupancy => 'Up to';

  @override
  String peopleCount(int count) {
    String _temp0 = intl.Intl.pluralLogic(count, locale: localeName, other: '$count people', one: '1 person');
    return '$_temp0';
  }

  @override
  String get factSmoking => 'Smoking';

  @override
  String get factVisitors => 'Visitors';

  @override
  String get factPets => 'Pets';

  @override
  String get factLastConfirmed => 'Availability confirmed';

  @override
  String shareText(String title, String price, String basis) {
    return '$title, $price a month ($basis)';
  }

  @override
  String get sortNeedsPriceBasis => 'Choose a price basis in Filters first';

  @override
  String get loadMoreButton => 'Show more rooms';

  @override
  String get resultsChanged => 'The results changed while you were scrolling.';

  @override
  String get searchAgain => 'Search again';

  @override
  String stationLimit(int stations, int lines) {
    return 'You can choose up to $stations stations and $lines lines.';
  }

  @override
  String get depositOneMonth => '1 month of rent';
}
