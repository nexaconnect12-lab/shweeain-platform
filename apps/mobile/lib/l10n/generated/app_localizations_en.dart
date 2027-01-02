// ignore: unused_import
import 'package:intl/intl.dart' as intl;

import 'app_localizations.dart';

// ignore_for_file: type=lint

/// The translations for English (`en`).
class AppLocalizationsEn extends AppLocalizations {
  AppLocalizationsEn([String locale = 'en']) : super(locale);

  @override
  String get appTitle => 'TohEain';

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
  String get availableNow => 'Available now';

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
  String get stationOnMap => 'Show on map';

  @override
  String get mapTitle => 'Map';

  @override
  String get mapOpen => 'Open the map';

  @override
  String get mapSearchHere => 'Search this area';

  @override
  String get mapAreaNote => 'The circle shows roughly where the room is, not the exact home.';

  @override
  String get mapRoughNote => 'The prices stand roughly where the rooms are, not at the exact home.';

  @override
  String get mapEmpty => 'No rooms match here. Move the map or use fewer filters.';

  @override
  String get mapThisRoom => 'This room';

  @override
  String get mapNearbyNote => 'The prices are other rooms.';

  @override
  String get mapNearbyEmpty => 'No other rooms in this area. Move the map to look somewhere else.';

  @override
  String get mapNearbyFailed => 'Other rooms could not be loaded.';

  @override
  String get mapOnlyTown => 'This ad names only the town, so its room is not on the map.';

  @override
  String mapNotAll(int count) {
    return 'Only the first $count rooms are shown. Zoom in and search the area to see more.';
  }

  @override
  String mapWithoutPlace(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count rooms are not on the map, because their ads name only the town.',
      one: '1 room is not on the map, because its ad names only the town.',
    );
    return '$_temp0';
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
  String get placeSearchLabel => 'MRT station, area or postal code';

  @override
  String get postalSearchHint =>
      'For example the postal code of your workplace or school. Rooms near it are shown, the nearest first.';

  @override
  String get postalSearchUnavailable =>
      'Postal codes cannot be looked up right now. Choose an MRT station or area, or try again later.';

  @override
  String postalNear(String code) {
    return 'Near $code';
  }

  @override
  String postalDistanceNote(String code) {
    return 'Straight-line distance from $code, approximate';
  }

  @override
  String postalDistanceMeters(String meters, String code) {
    return 'About $meters m from $code';
  }

  @override
  String postalDistanceKilometres(String km, String code) {
    return 'About $km km from $code';
  }

  @override
  String get placeAnyNote => 'Shows rooms that fit any one of the chosen places.';

  @override
  String get sortNearestPoint => 'Nearest to the postal code';

  @override
  String get placePickerTitle => 'Where to search';

  @override
  String get placeRecentTab => 'Recent';

  @override
  String get placeRecentEmpty => 'Your searches will appear here.';

  @override
  String get placeSavedTitle => 'Saved searches';

  @override
  String get placeAnywhere => 'All areas';

  @override
  String get areaSearchHint => 'Region or town name';

  @override
  String get areaSearchEmpty => 'No region or town with this name.';

  @override
  String get homeContinueTitle => 'Continue your search';

  @override
  String get homeNewestTitle => 'Newest rooms';

  @override
  String get homeSeeAll => 'See all rooms';

  @override
  String homeKept(String time) {
    return 'No connection. These rooms are from $time. They may have changed or be gone.';
  }

  @override
  String get similarRoomsTitle => 'Similar rooms';

  @override
  String similarRoomsMore(String station) {
    return 'More rooms near $station';
  }

  @override
  String get homeEmpty => 'No rooms yet. Please look again soon.';

  @override
  String get recentClear => 'Clear';

  @override
  String priceUpTo(String price) {
    return 'up to $price';
  }

  @override
  String get emptyFindRooms => 'Look for rooms';

  @override
  String get readMore => 'Read more';

  @override
  String get showLess => 'Show less';

  @override
  String get stationsByLineTitle => 'Stations by line';

  @override
  String get stationWholeLine => 'All stations of this line';

  @override
  String get filterDepositAndFee => 'Deposit and agent fee';

  @override
  String filterChosenCount(int count) {
    return '$count chosen';
  }

  @override
  String priceFrom(String price) {
    return 'from $price';
  }

  @override
  String get searchStationsShort => 'MRT';

  @override
  String get searchAreasShort => 'Areas';

  @override
  String searchResultCount(int count) {
    String _temp0 = intl.Intl.pluralLogic(count, locale: localeName, other: '$count rooms', one: '1 room');
    return '$_temp0';
  }

  @override
  String cardListedOn(String date) {
    return 'Listed $date';
  }

  @override
  String cardPhotoCount(int count) {
    String _temp0 = intl.Intl.pluralLogic(count, locale: localeName, other: '$count photos', one: '1 photo');
    return '$_temp0';
  }

  @override
  String get areaPickerTitle => 'Regions and towns';

  @override
  String get areaPickerHint => 'A region includes all its towns.';

  @override
  String get areaPickerEmpty => 'No areas found.';

  @override
  String get areaIncluded => 'Included in the region';

  @override
  String get areaOrStationNote => 'Shows rooms near a chosen station or in a chosen area.';

  @override
  String areaLimit(int count) {
    return 'You can choose up to $count areas.';
  }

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
  String get loading => 'Loading';

  @override
  String get loadMoreFailed => 'Could not load more rooms.';

  @override
  String get resultsEnd => 'That is all the rooms for this search.';

  @override
  String get stationPickerTitle => 'MRT stations and lines';

  @override
  String get stationSearchHint => 'Station name or code';

  @override
  String get stationSearchEmpty => 'No stations found.';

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
  String get filterWords => 'Search words';

  @override
  String get filterWordsHint =>
      'Looks in the title, the town and the MRT stations near the room, for example \"condo\" or \"Bugis\".';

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
  String get filterPeople => 'People';

  @override
  String get filterAdvertiser => 'Advertiser and photos';

  @override
  String get filterHasPhotos => 'Only rooms with photos';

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
  String get badgeContactVerified => 'Contact number confirmed';

  @override
  String get badgeContactVerifiedNote =>
      'The advertiser confirmed a contact number of this ad with a code. We did not check the person or the room.';

  @override
  String get leaseTermsNotStated => 'Lease terms not stated';

  @override
  String get detailUntitled => 'Room for rent';

  @override
  String get detailShare => 'Share';

  @override
  String get detailContact => 'Contact the advertiser';

  @override
  String get agoNow => 'just now';

  @override
  String agoHours(int count) {
    return '${count}h ago';
  }

  @override
  String agoDays(int count) {
    return '${count}d ago';
  }

  @override
  String detailPosted(String date) {
    return 'Posted $date';
  }

  @override
  String adNumber(String number) {
    return 'Ad number $number';
  }

  @override
  String detailViews(String count) {
    return 'Views: $count';
  }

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

  @override
  String get accountSignInTitle => 'Sign in to TohEain';

  @override
  String get accountSignInMessage => 'Sign in to post rooms and set up your advertiser profile.';

  @override
  String get signInButton => 'Sign in';

  @override
  String get signOutButton => 'Sign out';

  @override
  String get signedInTitle => 'You are signed in';

  @override
  String get signInUnavailable => 'Signing in did not work. Check your connection and try again.';

  @override
  String get sessionEnded => 'You were signed out. Sign in again to continue.';

  @override
  String get signInNotConfigured => 'Sign-in is not set up in this build of the app.';

  @override
  String get signOutConfirmTitle => 'Sign out?';

  @override
  String get signOutConfirmMessage => 'You will need to sign in again to post or manage rooms.';

  @override
  String get accountSectionAccount => 'Account';

  @override
  String get advertiserProfileTitle => 'Advertiser profile';

  @override
  String get advertiserProfileSubtitle => 'Set this up before you post a room';

  @override
  String get signInRequiredMessage => 'Sign in to set up your advertiser profile.';

  @override
  String get advertiserIntro => 'Tell tenants who is advertising. You need this before you can post a room.';

  @override
  String get advertiserTypeTitle => 'Who is advertising?';

  @override
  String get advertiserTypeOwner => 'Owner';

  @override
  String get advertiserTypeOwnerHint => 'You own the place.';

  @override
  String get advertiserTypeTenant => 'Main tenant';

  @override
  String get advertiserTypeTenantHint => 'You rent the place, and the owner allows you to rent out rooms.';

  @override
  String get advertiserTypeAgent => 'Property agent';

  @override
  String get advertiserTypeAgentHint => 'You are registered with the Council for Estate Agencies (CEA).';

  @override
  String get ceaNumberLabel => 'CEA registration number';

  @override
  String get ceaNumberHelp =>
      'For example R123456A. Your ads show it as declared by you: TohEain does not check it against the CEA register yet.';

  @override
  String get ceaNumberInvalid => 'Enter a number like R123456A or L1234567A.';

  @override
  String ceaNumberDeclared(String number) {
    return 'CEA $number (declared by the agent)';
  }

  @override
  String get saveButton => 'Save';

  @override
  String get changeButton => 'Change';

  @override
  String get declarationsTitle => 'Declarations';

  @override
  String get declarationsAccepted => 'Accepted';

  @override
  String get declarationsNeeded => 'Read and accept them before you post.';

  @override
  String get declarationsUpdated => 'The declarations have changed. Read and accept the new version.';

  @override
  String get declarationsIntro => 'These are your own statements. TohEain does not check ownership.';

  @override
  String get declarationsAgree => 'I have read these statements and they are true.';

  @override
  String get declarationsAccept => 'Accept';

  @override
  String get declarationsOpen => 'Read and accept';

  @override
  String get contactsTitle => 'Contact details';

  @override
  String get contactsIntro =>
      'Tenants can always message you in the app. Add a phone number or messaging account if you also want to be reached there.';

  @override
  String get contactAdd => 'Add contact';

  @override
  String get contactKindPhone => 'Phone';

  @override
  String get contactKindLabel => 'Type';

  @override
  String get contactValuePhoneLabel => 'Number with country code';

  @override
  String get contactValuePhoneHelp => 'For example +65 9123 4567. Singapore numbers can be entered without +65.';

  @override
  String get contactValueTelegramLabel => 'Telegram user name';

  @override
  String get contactShowOnListings => 'Show on my listings';

  @override
  String get contactShowOnListingsHint =>
      'Tenants see this contact on your ads once it is confirmed. You can change this at any time.';

  @override
  String get contactHidden => 'Not shown on listings';

  @override
  String get contactVerify => 'Verify';

  @override
  String get contactNotVerifiable => 'Cannot be verified yet';

  @override
  String get contactRemove => 'Remove';

  @override
  String get contactRemoveConfirmTitle => 'Remove this contact?';

  @override
  String get contactRemoveConfirmMessage => 'It will no longer be shown on your listings.';

  @override
  String get contactExists => 'You have already added this contact.';

  @override
  String get contactLimit => 'You cannot add more contacts.';

  @override
  String get contactValueInvalid => 'Check the number or user name.';

  @override
  String get contactsEmpty => 'No contact details yet.';

  @override
  String get verifyTitle => 'Verify contact';

  @override
  String verifyIntro(String value) {
    return 'We will send a 6-digit code to $value.';
  }

  @override
  String get verifySend => 'Send code';

  @override
  String get verifyResend => 'Send a new code';

  @override
  String verifyResendIn(int seconds) {
    return 'New code possible in $seconds s';
  }

  @override
  String get verifyCodeLabel => '6-digit code';

  @override
  String get verifyConfirm => 'Confirm';

  @override
  String verifySent(String time) {
    return 'Code sent. Enter it before $time.';
  }

  @override
  String get verifyDone => 'Contact verified';

  @override
  String get codeWrong => 'That code is not right.';

  @override
  String get codeExpired => 'The code has expired. Ask for a new one.';

  @override
  String get codeAttempts => 'Too many wrong codes. Ask for a new one.';

  @override
  String get codeCooldown => 'Wait a moment before asking for another code.';

  @override
  String get codeLimit => 'Too many codes today. Try again tomorrow.';

  @override
  String get codeUnavailable => 'Codes cannot be sent at the moment. Try again later.';

  @override
  String get codeCountryUnsupported => 'Codes cannot be sent to numbers in this country yet.';

  @override
  String get readyTitle => 'Ready to post';

  @override
  String get readyMessage => 'Your advertiser profile is complete. You can post rooms from the Post tab.';

  @override
  String get notReadyTitle => 'Before you post';

  @override
  String get notReadyDeclarations => 'Accept the declarations.';

  @override
  String get notReadyRestricted =>
      'Your account cannot post right now. If you asked to delete it, choose Keep my account under Your data.';

  @override
  String get contactVerifiedHint => 'Your ads show this badge when they offer a contact that you confirmed and show.';

  @override
  String get contactUnverifiedHint =>
      'Tenants see a contact only after you confirm it with a code. Ads that offer it then also show a badge.';

  @override
  String get contactChecksUnavailable =>
      'We cannot check phone numbers yet, so tenants do not see these contacts. They can message you in the app.';

  @override
  String get actionFailed => 'That did not work. Try again.';

  @override
  String get detailAdvertiser => 'Posted by';

  @override
  String get wizardStepLocation => 'Where is it?';

  @override
  String get wizardStepProperty => 'The home';

  @override
  String get wizardStepRooms => 'Rooms';

  @override
  String get wizardStepOffer => 'Rent and costs';

  @override
  String get wizardStepMoveIn => 'Move-in and rules';

  @override
  String get wizardStepAmenities => 'Amenities';

  @override
  String get amenitiesIntro =>
      'Tick what the home has, or skip this. What you do not tick is shown as not stated, never as missing.';

  @override
  String get amenitiesFilterHelp => 'Only rooms that state everything you choose are shown.';

  @override
  String get amenitiesDetailNote => 'Ask the advertiser about anything not listed here.';

  @override
  String get amenitiesLoadFailed => 'The amenities could not be loaded.';

  @override
  String amenitiesMax(int count) {
    return 'You can choose at most $count.';
  }

  @override
  String amenityRetired(String name) {
    return '$name (no longer offered)';
  }

  @override
  String get problemAmenityRetired => 'An amenity is no longer offered. Remove it under Amenities.';

  @override
  String get wizardStepPhotos => 'Photos';

  @override
  String get wizardStepText => 'Title and description';

  @override
  String get wizardStepContact => 'Contact';

  @override
  String get wizardStepPreview => 'Check and publish';

  @override
  String wizardProgress(int current, int total) {
    return 'Step $current of $total';
  }

  @override
  String get wizardBack => 'Back';

  @override
  String get wizardNext => 'Next';

  @override
  String get draftSaved => 'Saved';

  @override
  String get draftSaving => 'Saving';

  @override
  String get draftSaveFailed => 'Not saved yet';

  @override
  String get draftConflictShort => 'Changed elsewhere';

  @override
  String get draftConflict => 'This draft was changed on another device. Load the latest version to continue.';

  @override
  String get draftReload => 'Load latest';

  @override
  String get draftLimit => 'You have reached the most drafts you can keep. Finish or delete one first.';

  @override
  String get draftsTitle => 'Your drafts';

  @override
  String get draftUntitled => 'Untitled ad';

  @override
  String draftSavedAt(String date) {
    return 'Saved $date';
  }

  @override
  String get draftDeleteTitle => 'Delete this draft?';

  @override
  String get draftDeleteMessage => 'Its answers are deleted. Photos not used elsewhere are removed later.';

  @override
  String get draftDeleteButton => 'Delete draft';

  @override
  String get postNewAd => 'New ad';

  @override
  String get postSignInMessage => 'Sign in to post a room.';

  @override
  String get postAdvertiserTitle => 'Finish your advertiser profile';

  @override
  String get postAdvertiserMessage => 'Choose who you are and accept the declarations before posting.';

  @override
  String get postAdvertiserButton => 'Open advertiser profile';

  @override
  String get postEmptyTitle => 'No drafts yet';

  @override
  String get postEmptyMessage => 'Start a new ad. Your answers are saved as you go, so you can finish later.';

  @override
  String get postalCodeLabel => 'Postal code';

  @override
  String get postalCodeHint => 'We use it to find the address and nearby MRT stations. It is never shown on the ad.';

  @override
  String get postalLookUp => 'Find';

  @override
  String get appVersionTitle => 'App version';

  @override
  String get updateReadyTitle => 'A new version is ready';

  @override
  String get updateReadyMessage => 'Update TohEain to get the latest improvements and fixes.';

  @override
  String get updateAction => 'Update';

  @override
  String get updateNotNow => 'Not now';

  @override
  String get updateNeededTitle => 'Please update TohEain';

  @override
  String get updateNeededMessage =>
      'This version can no longer be used. Update it in Google Play to continue. Your ads, messages and saved rooms are kept.';

  @override
  String get updateNeededMessageApple =>
      'This version can no longer be used. Update it in the App Store to continue. Your ads, messages and saved rooms are kept.';

  @override
  String get updateStoreClosed => 'Google Play did not open. Open it and look for TohEain.';

  @override
  String get updateStoreClosedApple => 'The App Store did not open. Open it and look for TohEain.';

  @override
  String get dataSourcesTitle => 'Station and address data';

  @override
  String get dataSourcesNotice =>
      'Contains information from Train Station Codes and Chinese Names, LTA MRT Station Exit and Master Plan 2025 Planning Area Boundary accessed on 26 December 2026 from LTA DataMall and data.gov.sg, and addresses from OneMap (Singapore Land Authority), which is made available under the terms of the Singapore Open Data Licence version 1.0.';

  @override
  String get postalUnavailable => 'The address search is not available right now. Try again in a few minutes.';

  @override
  String get postalNotFound => 'This postal code was not found. Check it and try again.';

  @override
  String get postalAddressPrivate =>
      'The ad shows the street, the building name and the nearest station. For a landed house, a shophouse or \"Other property\" it shows only the town and the nearest station. It never shows the block, unit number or postal code.';

  @override
  String get nearbyStationsTitle => 'Nearby MRT stations';

  @override
  String get unitNumberLabel => 'Unit number (private)';

  @override
  String get unitNumberHint => 'Stored encrypted and never shown to anyone. Optional.';

  @override
  String get unitNumberInvalid => 'Write it like #05-123. It is saved once it has this form.';

  @override
  String get propertyTypeLabel => 'Type of home';

  @override
  String get flatTypeLabel => 'HDB flat type';

  @override
  String get ownerStayingLabel => 'Does the owner live there?';

  @override
  String get ownerStayingHdbHint =>
      'If the owner does not live there, HDB must have approved renting out the whole flat.';

  @override
  String get otherOccupantsLabel => 'Other people living there';

  @override
  String get otherOccupantsHint => 'Not counting the tenants of this ad. Leave empty if you prefer not to say.';

  @override
  String get roomsIntro => 'Add the rooms of the home that tenants should know about.';

  @override
  String roomNumber(int number) {
    return 'Room $number';
  }

  @override
  String get roomAdd => 'Add room';

  @override
  String get roomRemove => 'Remove room';

  @override
  String get roomTypeLabel => 'Room type';

  @override
  String get bathroomLabel => 'Bathroom';

  @override
  String get bedLabel => 'Bed';

  @override
  String get furnishingLabel => 'Furniture';

  @override
  String get roomMaxOccupancyLabel => 'Most people in this room';

  @override
  String get arrangementLabel => 'What are you renting out?';

  @override
  String get offerRoomsLabel => 'Which rooms?';

  @override
  String get rentLabel => 'Monthly rent';

  @override
  String get priceBasisLabel => 'The rent is';

  @override
  String get priceBasisHint => 'Say what the rent covers, so tenants can compare fairly.';

  @override
  String get depositLabel => 'Deposit';

  @override
  String get depositMonthsLabel => 'Deposit in months of rent';

  @override
  String get depositMonthsHint => 'For example 1 or 1.5.';

  @override
  String get agentFeeLabel => 'Agent fee';

  @override
  String get agentFeeAmountLabel => 'Agent fee amount';

  @override
  String get utilitiesLabel => 'Utilities';

  @override
  String get utilitiesAmountLabel => 'Utilities per month (about)';

  @override
  String get valueRequired => 'Required';

  @override
  String get availableFromLabel => 'Available from';

  @override
  String get availableFromPick => 'Choose a date';

  @override
  String get leaseLabel => 'Lease length in months';

  @override
  String get leaseHint => 'Leave empty if any length is fine.';

  @override
  String get leaseMinLabel => 'At least';

  @override
  String get leaseMaxLabel => 'At most';

  @override
  String get occupancyLabel => 'People in this offer';

  @override
  String get occupancyHint => 'How many may stay, and how many already stay.';

  @override
  String get occupancyMaxLabel => 'Most';

  @override
  String get occupancyCurrentLabel => 'Already living';

  @override
  String get forGenderLabel => 'For gender';

  @override
  String get genderMale => 'Male';

  @override
  String get genderFemale => 'Female';

  @override
  String get genderBoth => 'Both';

  @override
  String get genderMaleOnly => 'Male only';

  @override
  String get genderFemaleOnly => 'Female only';

  @override
  String get filterForGenderHint => 'Rooms for both are shown too.';

  @override
  String get couplesLabel => 'Couples';

  @override
  String get couplesWelcome => 'Welcome';

  @override
  String get couplesNot => 'Not possible';

  @override
  String get filterCouples => 'Couples welcome';

  @override
  String get airconLabel => 'Air-con use';

  @override
  String get airconHint => 'Leave empty if the room has no air-con.';

  @override
  String get airconAnyTime => 'Any time';

  @override
  String get airconLimitedHours => 'Certain hours only';

  @override
  String get floorLabel => 'Floor';

  @override
  String get floorHint => 'About how high the home is. The exact floor is not shown.';

  @override
  String get floorLow => 'Low';

  @override
  String get floorMiddle => 'Middle';

  @override
  String get floorHigh => 'High';

  @override
  String get cookingLabel => 'Cooking';

  @override
  String get smokingLabel => 'Smoking';

  @override
  String get visitorsLabel => 'Visitors';

  @override
  String get petsLabel => 'Pets';

  @override
  String get photosIntro => 'Add clear photos of the room and shared areas. The first photo is the cover.';

  @override
  String get photosPrivacy =>
      'Photos are made smaller, and location and camera details are removed before they are stored.';

  @override
  String get photosAdd => 'Add photos';

  @override
  String photosCount(int count, int max) {
    return '$count of $max photos';
  }

  @override
  String photosFailed(int count) {
    String _temp0 = intl.Intl.pluralLogic(count, locale: localeName, other: '$count photos', one: '1 photo');
    return '$_temp0 could not be added.';
  }

  @override
  String photosUploading(int done, int total) {
    return '$done of $total photos uploaded';
  }

  @override
  String photosNotUploaded(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count photos were not uploaded.',
      one: '1 photo was not uploaded.',
    );
    return '$_temp0';
  }

  @override
  String get photosLeaveOut => 'Leave out';

  @override
  String get photoCover => 'Cover photo';

  @override
  String photoNumber(int number) {
    return 'Photo $number';
  }

  @override
  String photoEnlarge(int number) {
    return 'Show photo $number large';
  }

  @override
  String get photoMakeCover => 'Make cover photo';

  @override
  String get photoRemove => 'Remove photo';

  @override
  String get photoLimit => 'You have uploaded the most photos allowed. Remove some you do not use.';

  @override
  String get photoTooLarge => 'This photo is too large.';

  @override
  String get photoTooSmall => 'This photo is too small. Use a sharper photo.';

  @override
  String get photoUnsupported => 'This file is not a photo the app can use. Use JPEG, PNG or WebP.';

  @override
  String get photoStorageUnavailable => 'Photos cannot be saved right now. Try again later.';

  @override
  String get textIntro =>
      'Write a title in Myanmar, English or both. The app can write a first version from your answers.';

  @override
  String get textNoContactHint =>
      'Do not put names of people, phone numbers, links or the unit number in the text: ads that have them are checked by a moderator first.';

  @override
  String get templateWrite => 'Write it for me';

  @override
  String get templateReplaceTitle => 'Replace your text?';

  @override
  String get templateReplaceMessage =>
      'The titles and descriptions in both languages are written again from your answers.';

  @override
  String get templateReplaceButton => 'Replace';

  @override
  String get aiTitle => 'AI help';

  @override
  String get aiNotice =>
      'When you tap a button, your answers about the room and your own text are sent to the AI company Anthropic in the USA. Your name, phone number and address are not sent.';

  @override
  String get aiWrite => 'Write with AI';

  @override
  String get aiToMyanmar => 'Translate to Myanmar';

  @override
  String get aiToEnglish => 'Translate to English';

  @override
  String get aiImprove => 'Make easier to read';

  @override
  String get aiWorking => 'AI is writing. This can take a minute.';

  @override
  String get aiCheck => 'Check that everything is right. If you use this text, it replaces yours below.';

  @override
  String get aiUse => 'Use this text';

  @override
  String get aiKeep => 'Keep mine';

  @override
  String get aiErrorDailyLimit =>
      'You have used all AI requests for today. You can use \"Write it for me\" at any time.';

  @override
  String get aiErrorUnavailable => 'AI help is not available right now. You can use \"Write it for me\" at any time.';

  @override
  String get aiErrorNotEnoughAnswers => 'Answer a few more questions about the room first.';

  @override
  String get aiErrorPersonalDetails =>
      'Your text seems to have a phone number, link, name or address in it. Remove it first, so it is not sent.';

  @override
  String get aiErrorNoText => 'AI could not write a good text this time. Try again, or use \"Write it for me\".';

  @override
  String get missingTitle => 'Not answered yet';

  @override
  String get missingMessage => 'Tenants often ask about these. You can answer them or leave them out.';

  @override
  String aiRemaining(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count AI requests left today',
      one: '1 AI request left today',
      zero: 'No AI requests left today',
    );
    return '$_temp0';
  }

  @override
  String get titleMyLabel => 'Title in Myanmar';

  @override
  String get titleEnLabel => 'Title in English';

  @override
  String get descriptionMyLabel => 'Description in Myanmar';

  @override
  String get descriptionEnLabel => 'Description in English';

  @override
  String templateTitle(String what, String home) {
    return '$what in $home';
  }

  @override
  String templateTitleNear(String what, String home, String station) {
    return '$what in $home near $station';
  }

  @override
  String templateTitleForMale(String room) {
    return 'Looking for a male roommate in $room';
  }

  @override
  String templateTitleForFemale(String room) {
    return 'Looking for a female roommate in $room';
  }

  @override
  String templateTitleStation(String what, String station) {
    return '$what near $station';
  }

  @override
  String templateRoom(String value) {
    return 'Room: $value';
  }

  @override
  String templateBathroom(String value) {
    return 'Bathroom: $value';
  }

  @override
  String templateFurnishing(String value) {
    return 'Furniture: $value';
  }

  @override
  String templateRent(String value) {
    return 'Rent: $value';
  }

  @override
  String templateDeposit(String value) {
    return 'Deposit: $value';
  }

  @override
  String templateUtilities(String value) {
    return 'Utilities: $value';
  }

  @override
  String templateAvailable(String value) {
    return 'Available from $value';
  }

  @override
  String templateLease(String value) {
    return 'Lease: $value';
  }

  @override
  String templateForGender(String value) {
    return 'For gender: $value';
  }

  @override
  String templateCooking(String value) {
    return 'Cooking: $value';
  }

  @override
  String templateSmoking(String value) {
    return 'Smoking: $value';
  }

  @override
  String templateVisitors(String value) {
    return 'Visitors: $value';
  }

  @override
  String templatePets(String value) {
    return 'Pets: $value';
  }

  @override
  String get templateCouples => 'Couples are welcome.';

  @override
  String templateAircon(String value) {
    return 'Air-con: $value';
  }

  @override
  String templateFloor(String value) {
    return 'Floor: $value';
  }

  @override
  String get templateOwnerStaying => 'The owner lives in the home.';

  @override
  String templateStation(String value) {
    return 'Near $value MRT station.';
  }

  @override
  String get contactChannelsLabel => 'How can tenants contact you?';

  @override
  String get contactChannelsHint =>
      'Tenants can always write to you in the app. You can offer other contacts too. They come from your advertiser profile, and tenants see one only after you confirmed it with a code.';

  @override
  String get contactChatAlways => 'Chat in the app: always on';

  @override
  String get contactInAppChat => 'Chat in the app';

  @override
  String get previewProblemsTitle => 'Still needed before publishing';

  @override
  String get previewReady => 'Ready to publish. It goes live at once.';

  @override
  String get previewWillBeReviewed => 'A moderator checks this ad before it is shown.';

  @override
  String get previewDeclarationsTitle => 'Your declarations';

  @override
  String get previewDeclarationsAccepted =>
      'By publishing, you confirm the declarations you accepted are true for this ad.';

  @override
  String get requiredMark => 'Required';

  @override
  String get requiredIntro => 'Questions marked Required must be answered before publishing. The others are optional.';

  @override
  String get requiredOpen => 'Please answer this.';

  @override
  String get requiredBasis => 'What the rent covers';

  @override
  String get requiredRoom => 'At least one room is required';

  @override
  String get requiredTitle => 'A title in one language is required';

  @override
  String get answerNotAccepted => 'Please check this answer.';

  @override
  String get wizardBackToCheck => 'Check again';

  @override
  String get previewProblemsHint => 'Tap a line to go to the question.';

  @override
  String get problemAnswerRefused => 'This answer could not be saved. Please change it.';

  @override
  String get problemPriceBasis =>
      'A rent per bed is only for a bed space, and a rent for the whole unit only for the whole home.';

  @override
  String get problemDeposit => 'Say how many months of rent the deposit is, from 0.5 to 24.';

  @override
  String get problemAgentFee => 'Write the amount of the agent fee.';

  @override
  String get problemMinLease => 'An HDB flat needs a minimum lease, and this one is missing or too short.';

  @override
  String get leaseHdbHint => 'An HDB flat needs a minimum lease. \"At most\" may stay empty.';

  @override
  String get numberAboveZero => 'Write an amount above 0.';

  @override
  String numberRange(String min, String max) {
    return 'Write a number from $min to $max.';
  }

  @override
  String numberHalfSteps(String min, String max) {
    return 'Write a number from $min to $max, in steps of 0.5. This is months of rent, not dollars.';
  }

  @override
  String problemFieldRequired(String step) {
    return 'Answer the missing question in: $step';
  }

  @override
  String get problemTooManyPhotos => 'The ad has too many photos. Remove some under Photos.';

  @override
  String get problemPhotoMissing => 'A photo is no longer available. Remove it and add it again.';

  @override
  String get problemAdvertiserNotReady => 'Finish your advertiser profile and accept the current declarations first.';

  @override
  String get problemOwnerStayingRequired => 'Say whether the owner lives in the flat.';

  @override
  String get publishBlocked => 'Something still stops publishing. Check the list and try again.';

  @override
  String get publishButton => 'Publish';

  @override
  String get publishForReview => 'Send for review';

  @override
  String get publishedLiveTitle => 'Your ad is live';

  @override
  String get publishedLiveMessage => 'Tenants can find it in search now.';

  @override
  String get publishedReviewTitle => 'Waiting for review';

  @override
  String get publishedReviewMessage => 'A moderator checks your ad before it is shown. Reasons:';

  @override
  String get publishedViewListing => 'View ad';

  @override
  String get publishedBackToAds => 'Back to my ads';

  @override
  String get reviewContactInText => 'The text has contact details.';

  @override
  String get reviewLinkInText => 'The text has a link.';

  @override
  String get reviewUnitInText => 'The text has a unit number.';

  @override
  String get reviewOffensiveWord => 'The text has a word that may offend people.';

  @override
  String get reviewNameInText => 'The text may have a person\'s name.';

  @override
  String get reviewDuplicate => 'It looks like another ad.';

  @override
  String get reviewFirstListing => 'It is your first ad.';

  @override
  String get reviewAll => 'All new ads are checked at the moment.';

  @override
  String get tooManyRequests => 'Too many tries. Wait a moment and try again.';

  @override
  String get myAdsTitle => 'My ads';

  @override
  String get myAdsEmptyTitle => 'No ads yet';

  @override
  String get myAdsEmptyMessage => 'Ads you publish appear here, with their views and what you can do next.';

  @override
  String get adStateActive => 'Live';

  @override
  String get adStatePendingReview => 'Waiting for review';

  @override
  String get adStatePaused => 'Paused';

  @override
  String get adStateRented => 'Rented';

  @override
  String get adStateExpired => 'Expired';

  @override
  String get adStateArchived => 'Archived';

  @override
  String get adStateRejected => 'Not approved';

  @override
  String get adStateRemoved => 'Removed';

  @override
  String adExpiresOn(String date) {
    return 'Visible until $date';
  }

  @override
  String adExpiresSoon(String date) {
    return 'Expires on $date. Repost to keep it visible.';
  }

  @override
  String get adExpiredMessage => 'This ad has expired. Repost it to show it again.';

  @override
  String adViews(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count views in 30 days',
      one: '1 view in 30 days',
      zero: 'No views in 30 days',
    );
    return '$_temp0';
  }

  @override
  String adRepostAvailableOn(String date) {
    return 'You can repost from $date.';
  }

  @override
  String get adReviewReasonsTitle => 'Why it waits for review';

  @override
  String get adRejectedMessage => 'A moderator did not approve this ad. Change it, then send it for review again.';

  @override
  String get adPendingMessage => 'A moderator checks this ad before it shows in search.';

  @override
  String get adAskTitle => 'Is the room still available?';

  @override
  String adAskMessage(String date) {
    return 'Please answer by $date. Without an answer the ad will be paused.';
  }

  @override
  String get adPausedWithoutAnswerMessage =>
      'Your ad is paused because you did not answer. If the room is still available, one tap shows it again.';

  @override
  String get adAnswerRented => 'Rented';

  @override
  String get adPausedMessage => 'Paused ads are hidden from search until you show them again.';

  @override
  String get adActionRepost => 'Repost';

  @override
  String get adActionEdit => 'Edit';

  @override
  String get adActionPause => 'Pause';

  @override
  String get adActionResume => 'Show again';

  @override
  String get adActionMarkRented => 'Mark as rented';

  @override
  String get adActionConfirmAvailability => 'Still available';

  @override
  String get adActionArchive => 'Archive';

  @override
  String get adActionDelete => 'Delete';

  @override
  String get adActionResubmit => 'Send for review again';

  @override
  String get adActionShare => 'Share';

  @override
  String get adActionView => 'View ad';

  @override
  String get adDeleteTitle => 'Delete this ad?';

  @override
  String get adDeleteMessage => 'It disappears from My ads. You cannot undo this.';

  @override
  String get adMarkRentedTitle => 'Mark as rented?';

  @override
  String get adMarkRentedMessage => 'The ad is hidden from search. You can repost it later.';

  @override
  String get adConfirmed => 'Thanks, tenants see that it is still available.';

  @override
  String get adDone => 'Done.';

  @override
  String get repostTitle => 'Repost ad';

  @override
  String get repostMessage => 'Check the rent and the move-in date. The ad then shows again as new.';

  @override
  String get repostConfirm => 'Repost now';

  @override
  String get repostDone => 'Your ad is live again.';

  @override
  String get repostPriceInvalid => 'Enter the monthly rent.';

  @override
  String get statsTitle => 'Views';

  @override
  String statsViews(int count) {
    String _temp0 = intl.Intl.pluralLogic(count, locale: localeName, other: '$count views', one: '1 view');
    return '$_temp0';
  }

  @override
  String statsShares(int count) {
    String _temp0 = intl.Intl.pluralLogic(count, locale: localeName, other: '$count shares', one: '1 share');
    return '$_temp0';
  }

  @override
  String get statsLast30Days => 'Last 30 days';

  @override
  String get statsNote => 'Your own views are not counted.';

  @override
  String get historyTitle => 'History';

  @override
  String get historySubmitted => 'Published';

  @override
  String get historyApproved => 'Approved';

  @override
  String get historyRejected => 'Not approved';

  @override
  String get historyEdited => 'Edited';

  @override
  String get historyHeldForReview => 'Sent for review';

  @override
  String get historyResubmitted => 'Sent for review again';

  @override
  String get historyPaused => 'Paused';

  @override
  String get historyPausedWithoutAnswer => 'Paused, no answer whether the room is still available';

  @override
  String get historyResumed => 'Shown again';

  @override
  String get historyMarkedRented => 'Marked as rented';

  @override
  String get historyExpired => 'Expired';

  @override
  String get historyReposted => 'Reposted';

  @override
  String get historyAvailabilityConfirmed => 'Confirmed still available';

  @override
  String get historyArchived => 'Archived';

  @override
  String get historyRemoved => 'Removed by a moderator';

  @override
  String get historyDeleted => 'Deleted';

  @override
  String get historyChangeText => 'text';

  @override
  String get historyChangePhotos => 'photos';

  @override
  String get historyChangeContact => 'contact';

  @override
  String get historyChangePrice => 'price';

  @override
  String get historyChangeAvailability => 'move-in';

  @override
  String get historyChangeDetails => 'details';

  @override
  String get editTitle => 'Edit ad';

  @override
  String get editSave => 'Save changes';

  @override
  String get editSaved => 'Changes saved.';

  @override
  String get editLockedTitle => 'Fixed after publishing';

  @override
  String get editLockedMessage =>
      'The address, the property and the rooms cannot change. Post a new ad for another room.';

  @override
  String get editHeldTitle => 'Waiting for review';

  @override
  String get editHeldMessage => 'A moderator checks your changes before the ad shows again.';

  @override
  String get editDiscardTitle => 'Discard your changes?';

  @override
  String get editDiscardMessage => 'They are not saved.';

  @override
  String get editDiscard => 'Discard';

  @override
  String get editConflict => 'This ad was changed on another device. Load the latest version to continue.';

  @override
  String get adInvalidState => 'This is not possible for the ad right now. Pull down to refresh.';

  @override
  String get adRepostTooSoon => 'This ad was posted recently. Try again later.';

  @override
  String get adOfferAlreadyLive => 'Another live ad already offers this room.';

  @override
  String get adTitleRequired => 'Add a title in Myanmar or English.';

  @override
  String get adContactRequired => 'Choose at least one way for tenants to contact you.';

  @override
  String get publishMaybeDone => 'We could not confirm the publish. Check My ads: the ad may already be there.';

  @override
  String get dialogOk => 'OK';

  @override
  String get wantedBrowseTitle => 'Room requests';

  @override
  String get wantedSignInMessage =>
      'Sign in to see and post room requests. Requests are shown only to signed-in members.';

  @override
  String get wantedBrowseEmptyTitle => 'No requests yet';

  @override
  String get wantedBrowseEmptyMessage => 'When people post what they are looking for, their requests appear here.';

  @override
  String get wantedLoadMore => 'Show more requests';

  @override
  String get wantedDetailTitle => 'Room request';

  @override
  String get wantedFindRooms => 'Find rooms like this';

  @override
  String get wantedSeeRoom => 'See the room';

  @override
  String get wantedManage => 'Manage my request';

  @override
  String get wantedMatchingButton => 'Requests that fit';

  @override
  String get wantedMatchingTitle => 'Requests that fit your room';

  @override
  String wantedMatchingIntro(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count people are looking for a room like yours.',
      one: '1 person is looking for a room like yours.',
    );
    return '$_temp0';
  }

  @override
  String get wantedMatchingEmptyTitle => 'No matching requests';

  @override
  String get wantedMatchingEmptyMessage => 'Nobody has asked for a room like this yet. Check again later.';

  @override
  String get myWantedTitle => 'My room requests';

  @override
  String get myWantedEmptyTitle => 'Tell people what you need';

  @override
  String get myWantedEmptyMessage =>
      'Post a room request or look for a roommate. Advertisers with a matching room can find you.';

  @override
  String get wantedNew => 'New request';

  @override
  String get wantedNewTitle => 'Post a request';

  @override
  String get wantedEditTitle => 'Change request';

  @override
  String get wantedPostInstead => 'Looking for a room? Post a request';

  @override
  String get wantedKindLabel => 'What are you looking for?';

  @override
  String get wantedKindRoomWanted => 'A room for me';

  @override
  String get wantedKindRoomWantedHint => 'You need a room or bed space.';

  @override
  String get wantedKindRoommateWanted => 'A roommate to rent with';

  @override
  String get wantedKindRoommateWantedHint => 'You want to find someone to rent a place together.';

  @override
  String get wantedKindExistingTenant => 'A flatmate for my place';

  @override
  String get wantedKindExistingTenantHint =>
      'You already rent and have a room or bed listed. People can open your listing, which shows you as its advertiser.';

  @override
  String get wantedKindGroup => 'A place for our group';

  @override
  String get wantedKindGroupHint => 'Two or more people looking to move in together.';

  @override
  String get wantedListingLabel => 'Your listing';

  @override
  String get wantedNoLiveListing => 'You have no live listing. Publish your room first, then post this request.';

  @override
  String get wantedStationsLabel => 'MRT stations';

  @override
  String get wantedStationsHint => 'Optional. Leave empty for anywhere.';

  @override
  String get wantedAreasLabel => 'Areas';

  @override
  String get wantedAreasHint => 'Optional. A room fits if it is near a chosen station or in a chosen area.';

  @override
  String get wantedChooseAreas => 'Choose areas';

  @override
  String get wantedAreasInvalid => 'Check the areas you chose.';

  @override
  String get wantedChooseStations => 'Choose stations or lines';

  @override
  String get wantedDistanceLabel => 'Distance to the station';

  @override
  String get wantedDistanceDefault => 'Usual distance (1 km)';

  @override
  String get wantedBudgetLabel => 'Budget';

  @override
  String get wantedBudgetMax => 'Most you can pay a month';

  @override
  String wantedBudgetUpTo(String amount, String basis) {
    return 'Up to $amount $basis';
  }

  @override
  String get wantedBudgetInvalid => 'Enter the most you can pay, for example 900.';

  @override
  String get wantedDepositInvalid => 'Enter the deposit as a number, or leave it empty.';

  @override
  String get wantedMoveInLabel => 'Move-in date';

  @override
  String wantedMoveInFrom(String date) {
    return 'Move in from $date';
  }

  @override
  String wantedMoveInFlexible(String date, int days) {
    return '$date, give or take $days days';
  }

  @override
  String get wantedExactDate => 'Exact date';

  @override
  String wantedFlexibleDays(int days) {
    String _temp0 = intl.Intl.pluralLogic(days, locale: localeName, other: 'Flexible by $days days');
    return '$_temp0';
  }

  @override
  String get wantedMoveInInvalid => 'Choose a move-in date from today up to a year ahead.';

  @override
  String get wantedRepostMoveIn => 'Confirm your move-in date';

  @override
  String get wantedPeopleLabel => 'People moving in';

  @override
  String wantedPeople(int count) {
    String _temp0 = intl.Intl.pluralLogic(count, locale: localeName, other: '$count people', one: '1 person');
    return '$_temp0';
  }

  @override
  String get wantedFewer => 'Fewer people';

  @override
  String get wantedMore => 'More people';

  @override
  String get wantedMaxSharingLabel => 'Most people sharing the room';

  @override
  String get wantedLeaseLabel => 'Lease length';

  @override
  String wantedLeaseMonths(int months) {
    String _temp0 = intl.Intl.pluralLogic(months, locale: localeName, other: '$months months', one: '1 month');
    return '$_temp0';
  }

  @override
  String get wantedAny => 'Any';

  @override
  String get wantedAboutMeLabel => 'About me';

  @override
  String get wantedLookingForLabel => 'I prefer';

  @override
  String get wantedAmenitiesLabel => 'Amenities I would like';

  @override
  String get wantedAmenitiesHint => 'Owners see these. Rooms that do not state them are still found for you.';

  @override
  String get wantedLifestyleHint =>
      'Only everyday habits. Do not ask for or describe race, religion, nationality, gender or age.';

  @override
  String get wantedDescriptionLabel => 'A few words';

  @override
  String get wantedDescriptionHint =>
      'Write in Myanmar, English or both. No names of people, phone numbers or links: requests that have them wait for a check.';

  @override
  String get wantedDescriptionMy => 'In Myanmar';

  @override
  String get wantedDescriptionEn => 'In English';

  @override
  String get wantedDescriptionRequired => 'Write a few words about yourself in Myanmar or English.';

  @override
  String get wantedContactLabel => 'How people may contact you';

  @override
  String get wantedPost => 'Post request';

  @override
  String get wantedSave => 'Save changes';

  @override
  String get wantedSaved => 'Your request is live.';

  @override
  String get wantedHeldForReview => 'Saved. A moderator checks your request before it is shown.';

  @override
  String get wantedStateFound => 'Found';

  @override
  String get wantedEdit => 'Edit';

  @override
  String get wantedPause => 'Pause';

  @override
  String get wantedResume => 'Show again';

  @override
  String get wantedMarkFound => 'I found a place';

  @override
  String get wantedArchive => 'Close';

  @override
  String get wantedResubmit => 'Send for review again';

  @override
  String get wantedRepost => 'Repost';

  @override
  String get wantedReposted => 'Your request is shown again for another period.';

  @override
  String get wantedDelete => 'Delete';

  @override
  String get wantedDeleteTitle => 'Delete this request?';

  @override
  String get wantedDeleteMessage => 'It is removed from your list and cannot be shown again.';

  @override
  String wantedExpiresOn(String date) {
    return 'Shown until $date';
  }

  @override
  String get wantedPausedMessage => 'Paused: nobody sees this request until you show it again.';

  @override
  String get wantedExistingTenantLine => 'Looking for a flatmate for a listed room';

  @override
  String get wantedOpenAdsLimit => 'You have the most open requests allowed. Close one first.';

  @override
  String get wantedEmailUnverified => 'Verify your email address before posting a request.';

  @override
  String get wantedAccountClosing => 'Your account is being deleted. Cancel the deletion to post or show requests.';

  @override
  String get wantedListingInvalid => 'Choose one of your own live listings.';

  @override
  String get wantedReviewProtectedAttribute =>
      'The text mentions race, religion, nationality, sex or age. A moderator checks that it describes you and does not exclude people.';

  @override
  String get wantedDescriptionMyInvalid =>
      'The Myanmar description has no Myanmar text. Write it in Myanmar, or use the English field.';

  @override
  String get wantedDescriptionTooLong => 'The description is too long. Shorten it a little.';

  @override
  String get wantedDescriptionInvalid =>
      'The description contains hidden characters. Retype it without copying from elsewhere.';

  @override
  String get wantedStationsInvalid => 'Check the stations, lines and distance you chose.';

  @override
  String get wantedLifestyleInvalid => 'One of the lifestyle choices is no longer offered. Choose again.';

  @override
  String get wantedGroupSizeInvalid => 'A group is 2 to 8 people.';

  @override
  String get wantedCheckFields => 'Some details could not be saved. Check the form and try again.';

  @override
  String get savedSignInMessage =>
      'Sign in to save rooms and searches. They are kept with your account on all your phones.';

  @override
  String get savedRoomsTab => 'Rooms';

  @override
  String get savedSearchesTab => 'Searches';

  @override
  String get savedRoomsEmptyTitle => 'No saved rooms yet';

  @override
  String get savedRoomsEmptyMessage => 'Tap the heart on a room to keep it here.';

  @override
  String get savedRoomUnavailableTitle => 'No longer available';

  @override
  String get savedRoomUnavailableMessage => 'This room was rented out, expired or removed.';

  @override
  String get savedRemove => 'Remove';

  @override
  String get savedSearchesEmptyTitle => 'No saved searches yet';

  @override
  String get savedSearchesEmptyMessage => 'Save a search from the results to be told about new rooms that fit.';

  @override
  String get alertFrequencyInstant => 'Right away';

  @override
  String get alertFrequencyDaily => 'Once a day';

  @override
  String savedSearchAlertsOn(String frequency) {
    return 'Alerts: $frequency';
  }

  @override
  String get savedSearchAlertsOff => 'Alerts off';

  @override
  String get savedSearchOptions => 'Search options';

  @override
  String get savedSearchDeleteTitle => 'Remove this search?';

  @override
  String savedSearchDeleteMessage(String name) {
    return '\"$name\" and its alerts will be removed.';
  }

  @override
  String get savedSearchTurnAlertsOff => 'Turn alerts off';

  @override
  String get savedSearchTurnAlertsOn => 'Turn alerts on';

  @override
  String get savedRemoveRoom => 'Remove from saved';

  @override
  String get savedSaveRoom => 'Save room';

  @override
  String get savedSearchSignInMessage => 'Sign in to save searches and get alerts.';

  @override
  String get savedSearchSaved => 'Search saved. We will tell you about new rooms that fit.';

  @override
  String get savedSearchDialogTitle => 'Save search';

  @override
  String get savedSearchNameLabel => 'Name';

  @override
  String get savedSearchNameHint => 'For example: Near work';

  @override
  String get savedSearchAlertLabel => 'Tell me about new rooms';

  @override
  String get savedSearchAlertHint => 'Alerts are free. No pushes between 22:00 and 08:00; they wait until morning.';

  @override
  String get savedSearchSave => 'Save';

  @override
  String get savedRoomsLimit => 'You have saved the most rooms allowed. Remove some first.';

  @override
  String get savedSearchesLimit => 'You have saved the most searches allowed. Remove one first.';

  @override
  String get inboxTitle => 'Notifications';

  @override
  String get inboxMarkAllRead => 'Mark all as read';

  @override
  String get inboxSignInMessage => 'Sign in to see alerts about new rooms and your ads.';

  @override
  String get inboxEmptyTitle => 'Nothing here yet';

  @override
  String get inboxEmptyMessage => 'Alerts for your saved searches and your ads will appear here.';

  @override
  String get inboxLoadMore => 'Show older notifications';

  @override
  String inboxSavedSearchTitle(String name) {
    return 'New room for \"$name\"';
  }

  @override
  String get inboxSavedSearchMessage => 'A new room fits your saved search.';

  @override
  String get inboxWantedTitle => 'Someone is looking for a room like yours';

  @override
  String get inboxWantedMessage => 'A new room request fits one of your ads.';

  @override
  String get inboxExpiryTitle => 'Your ad expires soon';

  @override
  String get inboxExpiryMessage => 'Repost it to keep it online, or mark it as rented.';

  @override
  String get inboxAskMessage => 'Tap to answer. Without an answer the ad will be paused.';

  @override
  String get inboxPausedTitle => 'Your ad is paused';

  @override
  String get inboxPausedMessage => 'Still available? Tap to show it again.';

  @override
  String get inboxUnread => 'Unread';

  @override
  String inboxBellUnread(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: 'Notifications, $count unread',
      one: 'Notifications, 1 unread',
    );
    return '$_temp0';
  }

  @override
  String get notificationSettingsTitle => 'Notifications';

  @override
  String get notificationSettingsOpen => 'Notification settings';

  @override
  String get notificationSettingsSubtitle => 'Alerts on this phone';

  @override
  String get notificationSettingsIntro => 'Choose which alerts come to your phone. Your inbox keeps all of them.';

  @override
  String get notificationBlocked =>
      'Your phone does not show notifications from TohEain. Allow them in the phone\'s settings.';

  @override
  String get notificationBlockedButton => 'Open phone settings';

  @override
  String get notificationHelpTitle => 'Notifications do not arrive?';

  @override
  String get notificationHelp =>
      'Some phones, such as vivo, Xiaomi, Redmi and Oppo, stop apps in the background. Then nothing arrives until you open TohEain again. In the phone\'s settings for TohEain, allow Autostart and background battery use.';

  @override
  String get notificationPushEnabled => 'Phone notifications';

  @override
  String get notificationQuietHours => 'None between 22:00 and 08:00 Singapore time.';

  @override
  String get notificationSavedSearches => 'New rooms for saved searches';

  @override
  String get notificationWanted => 'People looking for a room like yours';

  @override
  String get notificationExpiry => 'Reminders about my ads';

  @override
  String get messagesSignInMessage => 'Sign in to message advertisers and people looking for rooms. Messaging is free.';

  @override
  String get messagesEmptyTitle => 'No messages yet';

  @override
  String get messagesEmptyMessage => 'Open a room or a room request and tap Message to start a conversation.';

  @override
  String get messagesLoadMore => 'Show older conversations';

  @override
  String get messagesRoomRequest => 'Room request';

  @override
  String get messagesYourRoomRequest => 'Your room request';

  @override
  String messagesOther(String text) {
    return 'The other person: $text';
  }

  @override
  String messagesYou(String text) {
    return 'You: $text';
  }

  @override
  String messagesUnread(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count unread messages',
      one: '1 unread message',
    );
    return '$_temp0';
  }

  @override
  String get messagesHide => 'Remove from list';

  @override
  String get messagesHidden => 'Conversation removed. It comes back if a new message arrives.';

  @override
  String get messagesErrorBlocked => 'You cannot message this person.';

  @override
  String get messagesErrorOffensive =>
      'Not sent: the message has a word that is not allowed. Change it and send it again.';

  @override
  String get messagesErrorLimit => 'You have started the most conversations allowed today. Try again tomorrow.';

  @override
  String get messagesErrorUnverified => 'Verify your email address before contacting someone new.';

  @override
  String get messagesErrorOwnAd => 'This is your own ad, so you cannot contact yourself about it.';

  @override
  String get messagesErrorNotOffered => 'This advertiser does not take messages in the app.';

  @override
  String get messagesErrorUnavailable => 'This ad is no longer available.';

  @override
  String get messagesErrorClosing => 'Your account is being deleted, so you cannot send messages.';

  @override
  String get messagesErrorCharacters => 'The message has characters that cannot be sent.';

  @override
  String get messagesErrorTooFast => 'You are sending too fast. Wait a moment.';

  @override
  String get messagesSendFailed => 'The message was not sent. Try again.';

  @override
  String get messagesCannotSend => 'You can no longer send messages in this conversation.';

  @override
  String get messagesLoadOlder => 'Show earlier messages';

  @override
  String get messagesSeen => 'Seen';

  @override
  String get messagesOptions => 'Message options';

  @override
  String get messagesReply => 'Reply';

  @override
  String get messagesCancelReply => 'Cancel the reply';

  @override
  String messagesReactWith(String emoji) {
    return 'React with $emoji';
  }

  @override
  String get messagesDeleteForMe => 'Delete for me';

  @override
  String get messagesDeleteTitle => 'Delete this message for you?';

  @override
  String get messagesDeleteMessage => 'You will not see it any more. The other person still can.';

  @override
  String get messagesQuoteDeleted => 'You deleted this message';

  @override
  String get messagesActionFailed => 'That did not work. Try again.';

  @override
  String get messagesErrorGone => 'This message is no longer here.';

  @override
  String get messagesEdit => 'Edit';

  @override
  String get messagesEditing => 'Edit message';

  @override
  String get messagesCancelEdit => 'Stop editing';

  @override
  String get messagesEdited => 'Edited';

  @override
  String get messagesDeleteForAll => 'Delete for everyone';

  @override
  String get messagesDeleteAllTitle => 'Delete this message for both of you?';

  @override
  String get messagesDeleteAllMessage =>
      'You will both see \"This message was deleted\". If the other person reports this chat, our staff can still read it.';

  @override
  String get messagesDeleted => 'This message was deleted';

  @override
  String get messagesErrorEditClosed => 'This message can no longer be edited.';

  @override
  String get messagesPin => 'Pin to the top';

  @override
  String get messagesUnpin => 'Unpin from the top';

  @override
  String get messagesPinned => 'Pinned';

  @override
  String get messagesErrorPinLimit => 'You cannot pin any more chats. Unpin one first.';

  @override
  String get messagesStar => 'Add a star';

  @override
  String get messagesUnstar => 'Remove the star';

  @override
  String get messagesStarred => 'With a star';

  @override
  String get messagesStarredTitle => 'Starred messages';

  @override
  String get messagesStarredEmptyTitle => 'No starred messages yet';

  @override
  String get messagesStarredEmptyMessage =>
      'Press and hold a message in a chat and tap \"Add a star\", for example on an address or a viewing time. You find it here again. Only you can see your stars.';

  @override
  String get messagesSafety =>
      'Never pay a deposit or rent before you have seen the room and met the advertiser. Report anyone who asks.';

  @override
  String get messagesComposerHint => 'Write a message';

  @override
  String get messagesSend => 'Send';

  @override
  String get messagesMoreActions => 'More actions';

  @override
  String get messagesViewListing => 'View the room';

  @override
  String get messagesViewRequest => 'View the request';

  @override
  String get messagesReport => 'Report';

  @override
  String get messagesReportConversation => 'Report this chat';

  @override
  String get messagesBlock => 'Block';

  @override
  String get messagesBlockConfirmTitle => 'Block this person?';

  @override
  String get messagesBlockConfirmMessage => 'Neither of you will be able to message the other.';

  @override
  String get messagesBlocked => 'Blocked. To undo this, go to Account, then Blocked people.';

  @override
  String get messagesReportSent => 'Thank you. We will review your report.';

  @override
  String get messagesReportTitle => 'Why are you reporting this?';

  @override
  String get messagesReportSpam => 'Spam';

  @override
  String get messagesReportScam => 'Scam or asking for money';

  @override
  String get messagesReportHarassment => 'Harassment';

  @override
  String get messagesReportOther => 'Something else';

  @override
  String get messagesReportAlsoBlock => 'Also block this person';

  @override
  String get messagesNewTitle => 'New message';

  @override
  String get messagesFirstHint =>
      'Introduce yourself and ask about the room. Your email and phone number are not shared.';

  @override
  String get messagesFirstHintRequest => 'Tell them about your room. Your email and phone number are not shared.';

  @override
  String get messagesStarters => 'Tap to add to your message. You can change it before sending.';

  @override
  String get messagesAdSays => 'The ad already says';

  @override
  String get messagesAdSaysHint => 'Is that enough? Tap the question again to take it out of your message.';

  @override
  String get messagesAnswerAvailable => 'Yes, the room is still available.';

  @override
  String get messagesAnswerViewing => 'When would you like to come?';

  @override
  String get messagesAnswerPeople => 'How many people will stay?';

  @override
  String get messagesAnswerLater => 'Thank you, I will answer soon.';

  @override
  String get messagesAnswerRented => 'Sorry, the room is already rented.';

  @override
  String get messagesAnswers => 'Suggested answers';

  @override
  String get messagesAnswerWhen => 'Yes. Which day and time suits you?';

  @override
  String get messagesAnswerOtherDay => 'Sorry, is another day possible?';

  @override
  String get messagesAnswerWelcome => 'You are welcome.';

  @override
  String get messagesAnswerThanks => 'Thank you.';

  @override
  String get messagesAnswerTellingThanks => 'Thank you for telling me.';

  @override
  String get messagesAnswerSeeFirst => 'I would like to see the room first.';

  @override
  String get messagesAnswerEvening => 'Can I come this evening?';

  @override
  String get messagesAnswerWeekend => 'Can I come this weekend?';

  @override
  String get messagesAnswerOnePerson => 'One person.';

  @override
  String get messagesAnswerTwoPeople => 'Two people.';

  @override
  String get messagesAskAvailable => 'Is the room still available?';

  @override
  String get messagesAskViewing => 'When can I come and see the room?';

  @override
  String get messagesAskPeople => 'How many people live in the home?';

  @override
  String get messagesAskUtilities => 'Are water, electricity and Wi-Fi included in the rent?';

  @override
  String get messagesAskCooking => 'Can I cook at home?';

  @override
  String get messagesOfferRoom => 'I have a room for rent. Are you still looking?';

  @override
  String get messagesOfferMoveIn => 'When would you like to move in?';

  @override
  String get messagesOfferViewing => 'Would you like to come and see the room?';

  @override
  String get contactTitle => 'Contact the advertiser';

  @override
  String get contactSignIn => 'Sign in to message the advertiser or see their contact details.';

  @override
  String get contactMessage => 'Message in the app';

  @override
  String get contactShowDetails => 'Show contact details';

  @override
  String get whatsAppCheckButton => 'Confirm on WhatsApp';

  @override
  String whatsAppCheckIntro(String value) {
    return 'Send us a WhatsApp message from $value, so that we know the number is yours. The message is written for you: just press Send, then come back here.';
  }

  @override
  String get whatsAppCheckWaiting => 'Waiting for your message...';

  @override
  String get whatsAppCheckAgain => 'I have sent it';

  @override
  String get whatsAppCheckNotYet =>
      'Your message has not arrived yet. Send it from this number, without changing the text.';

  @override
  String whatsAppCheckText(String code) {
    return 'I want to confirm this WhatsApp number for my TohEain account. Code: $code';
  }

  @override
  String get contactWhatsAppHint =>
      'Tenants see a WhatsApp number after you confirm it with a message to us. We cannot check other numbers yet, so tenants do not see them.';

  @override
  String whatsAppAdText(String title) {
    return 'Hello, I saw your ad on TohEain: $title';
  }

  @override
  String get contactNone => 'No contact details are available for this room.';

  @override
  String get contactDetailsNote =>
      'Shown with the consent of the advertiser. Do not pay before you have seen the room.';

  @override
  String get contactCopy => 'Copy';

  @override
  String get contactCopied => 'Copied';

  @override
  String get contactRevealLimit => 'You have seen the most contact details allowed today. Try again tomorrow.';

  @override
  String get shareSheetTitle => 'Share this room';

  @override
  String get shareQrLabel => 'QR code of the link to this room';

  @override
  String get shareQrHint => 'Someone nearby can scan this to open the room.';

  @override
  String get shareSheetLink => 'Share link';

  @override
  String get wantedMessage => 'Message';

  @override
  String get wantedContactNote =>
      'Your name and contact details are never shown on a request. Members can message you in the app.';

  @override
  String get notificationMessages => 'New messages';

  @override
  String get notificationMessageText => 'Show message text';

  @override
  String get notificationMessageTextHint => 'Turn this off if other people can see your phone.';

  @override
  String get messagesErrorTooLong => 'The message is too long. Shorten it and try again.';

  @override
  String get reportAction => 'Report this ad';

  @override
  String get reportTitle => 'Why are you reporting this ad?';

  @override
  String get reportReasonScam => 'Scam or fraud';

  @override
  String get reportReasonDanger => 'Danger or threat';

  @override
  String get reportReasonWrongInformation => 'Wrong information';

  @override
  String get reportReasonAlreadyRented => 'Already rented';

  @override
  String get reportReasonOffensive => 'Offensive';

  @override
  String get reportReasonDiscriminatory => 'Discriminatory';

  @override
  String get reportReasonOther => 'Something else';

  @override
  String get reportDetailsLabel => 'Details (optional)';

  @override
  String get reportDetailsHint => 'Tell us what is wrong. Do not include phone numbers or other personal details.';

  @override
  String get reportSubmit => 'Send report';

  @override
  String get reportSent => 'Thank you. Our team will review this ad.';

  @override
  String get reportSignIn => 'Sign in to report an ad.';

  @override
  String get reportErrorUnverified => 'Verify your email address before reporting an ad.';

  @override
  String get reportErrorOwnContent => 'You cannot report your own ad.';

  @override
  String get reportErrorRestricted => 'Your account cannot send reports right now.';

  @override
  String get reportErrorNotFound =>
      'This ad is no longer shown. You can report it only if you wrote about it in the app or opened its contact details.';

  @override
  String get reportErrorDailyLimit => 'You have sent the most reports allowed today. Try again tomorrow.';

  @override
  String get reportErrorTooFast => 'Too many attempts in a short time. Wait a moment, then try again.';

  @override
  String get reportErrorTooLong => 'The details are too long. Shorten them and try again.';

  @override
  String get reportErrorCharacters => 'The details have characters that cannot be sent.';

  @override
  String get reportErrorFailed => 'We could not send your report. Try again in a moment.';

  @override
  String get inboxModerationListingRemovedTitle => 'Your listing was removed';

  @override
  String get inboxModerationListingRejectedTitle => 'Your listing was not approved';

  @override
  String get inboxModerationRequestRemovedTitle => 'Your room request was removed';

  @override
  String get inboxModerationRequestRejectedTitle => 'Your room request was not approved';

  @override
  String inboxModerationRejectedMessage(String reason) {
    return 'Reason: $reason. Edit it and submit again.';
  }

  @override
  String inboxModerationRemovedMessage(String reason) {
    return 'Reason: $reason.';
  }

  @override
  String get moderationReasonMisleading => 'misleading information';

  @override
  String get moderationReasonProhibited => 'content that is not allowed';

  @override
  String get moderationReasonDuplicate => 'duplicate ad';

  @override
  String get moderationReasonDiscriminatory => 'discriminatory content';

  @override
  String get moderationReasonScam => 'suspected scam';

  @override
  String get moderationReasonPoorQuality => 'poor quality';

  @override
  String get moderationReasonAlreadyRented => 'already rented';

  @override
  String get moderationReasonOther => 'other';

  @override
  String reportDetailsRemaining(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count characters left',
      one: '1 character left',
    );
    return '$_temp0';
  }

  @override
  String get helpTitle => 'Help and safety';

  @override
  String get privacyNoticeTitle => 'Privacy notice';

  @override
  String get privacyNoticeSubtitle => 'Opens our website in the browser';

  @override
  String get termsTitle => 'Terms of use';

  @override
  String get termsIntro =>
      'Before you post or write for the first time, please read and accept our terms of use. In short:';

  @override
  String get termsPointTrue => 'Post only real rooms and requests, with true details and your own photos.';

  @override
  String get termsPointBanned =>
      'Not allowed: fraud, sexual content, violence or threats, hate, harassment, discrimination, anything illegal, and spam.';

  @override
  String get termsPointPeople => 'Share other people\'s private details or photos only with their permission.';

  @override
  String get termsPointAction =>
      'You can report content and block people. We remove what breaks the rules and can suspend accounts.';

  @override
  String get termsPointSafe => 'TohEain is not a party to your rental agreement. See the room before you pay.';

  @override
  String get termsReadAll => 'Read the full terms';

  @override
  String get termsAgree => 'I am 18 or over and I accept the terms of use';

  @override
  String get termsAccept => 'Accept';

  @override
  String get termsNotNow => 'Not now';

  @override
  String get termsAccepted => 'You have accepted the terms of use.';

  @override
  String get termsContinue => 'Continue';

  @override
  String get termsRequiredMessage => 'Accept the terms of use first. Try again to see them.';

  @override
  String get accountDataTitle => 'Your data';

  @override
  String get accountDataSubtitle => 'Download a copy or delete your account';

  @override
  String get exportTitle => 'Download your data';

  @override
  String get exportMessage =>
      'You get one ZIP file with your profile, contacts, ads, room requests, saved items, settings, the messages you sent, and the photos of your ads. Ads you deleted are not included.';

  @override
  String get exportPrivate =>
      'We ask you to sign in again first. The file contains private information: save it somewhere safe.';

  @override
  String get exportButton => 'Download my data';

  @override
  String get exportWorking => 'Preparing your file...';

  @override
  String get deleteAccountTitle => 'Delete your account';

  @override
  String get deleteAccountErased =>
      'Your ads are hidden and your room requests are closed at once. Later your account is erased for good: profile, contacts, ads, photos, room requests, saved items and conversations.';

  @override
  String deleteAccountGrace(int days) {
    String _temp0 = intl.Intl.pluralLogic(
      days,
      locale: localeName,
      other: 'You have $days days to change your mind.',
      one: 'You have 1 day to change your mind.',
      zero: 'The account is erased shortly after you ask.',
    );
    return '$_temp0';
  }

  @override
  String get deleteAccountKept =>
      'What we keep: ads and messages that someone reported, and reports you sent, while they are needed; a record of the deletion and of account actions; and, if the account was suspended, the record of it and a scrambled code of the e-mail address.';

  @override
  String deleteAccountDelay(int days) {
    return 'It can take longer in some cases, but at most $days days after your request. We send you an e-mail when it is done.';
  }

  @override
  String get deleteAccountButton => 'Delete account';

  @override
  String get deleteAccountConfirmTitle => 'Delete your account?';

  @override
  String deleteAccountConfirmMessage(int days) {
    String _temp0 = intl.Intl.pluralLogic(
      days,
      locale: localeName,
      other:
          'Your ads are hidden and your room requests are closed now. After $days days your account and data are erased and cannot be restored. You sign in once more to confirm.',
      one: 'Your ads are hidden and your room requests are closed now. After 1 day your account and data are erased and cannot be restored. You sign in once more to confirm.',
      zero: 'Your account and data are erased. This cannot be undone. You sign in once more to confirm.',
    );
    return '$_temp0';
  }

  @override
  String get deleteAccountPendingTitle => 'Your account will be deleted';

  @override
  String deleteAccountPendingMessage(String date, String latest) {
    return 'Deletion is planned for $date and is finished by $latest at the latest. Your ads are hidden and your room requests are closed. You can keep your account until the deletion starts. We send you an e-mail when it is done.';
  }

  @override
  String get deleteAccountCancel => 'Keep my account';

  @override
  String get deleteAccountCancelled =>
      'Your account stays. Show your hidden ads again under My ads. Closed room requests must be posted again.';

  @override
  String get deleteAccountInProgress => 'The deletion has already started and cannot be stopped.';

  @override
  String get identityOtherAccount => 'You signed in to a different account. Nothing was changed.';

  @override
  String get identityExpired => 'Please sign in again to confirm it is you.';

  @override
  String get historyRestored => 'Given back after another review';

  @override
  String get inboxModerationListingRestoredTitle => 'Your listing was given back';

  @override
  String get inboxModerationListingDeclinedTitle => 'Your listing stays removed';

  @override
  String get inboxModerationRequestRestoredTitle => 'Your room request was given back';

  @override
  String get inboxModerationRequestDeclinedTitle => 'Your room request stays removed';

  @override
  String get inboxModerationRestoredMessage =>
      'We looked again and gave it back. It is still hidden; open it to show it again.';

  @override
  String appealRemoved(String date, String reason) {
    return 'A moderator removed this ad on $date. Reason: $reason.';
  }

  @override
  String appealOffer(String date) {
    return 'If you think this is wrong, ask for another review until $date. Someone else will look at it. You can ask once.';
  }

  @override
  String get appealAction => 'Ask for another review';

  @override
  String get appealHint => 'Say why the ad should come back. Do not include phone numbers or other personal details.';

  @override
  String get appealLabel => 'Your explanation';

  @override
  String get appealSubmit => 'Send';

  @override
  String get appealSent => 'Sent. We will tell you the result in your notifications.';

  @override
  String appealOpen(String date) {
    return 'You asked for another review on $date. We will tell you the result in your notifications.';
  }

  @override
  String get appealDeclined => 'Someone else looked again. The ad stays removed. This decision is final.';

  @override
  String get appealClosed => 'Your request is closed.';

  @override
  String get appealTooLate => 'The time to ask for another review is over.';

  @override
  String get appealErrorAlreadyMade => 'You already asked for another review of this ad.';

  @override
  String get blockedTitle => 'Blocked people';

  @override
  String get blockedSubtitle => 'See who you blocked, or unblock them';

  @override
  String get blockedMessage =>
      'You and these people cannot message each other, and you do not see their ads in search.';

  @override
  String get blockedEmptyTitle => 'You have not blocked anyone';

  @override
  String get blockedEmptyMessage =>
      'To block someone, open your conversation with them and choose Block from the menu.';

  @override
  String get blockedUnknown => 'Blocked person';

  @override
  String get blockedAdvertiser => 'The person who posted this ad';

  @override
  String get blockedWroteAboutAd => 'A person who wrote to you about this ad';

  @override
  String get blockedSeeker => 'The person looking for a room';

  @override
  String get blockedWroteAboutRequest => 'A person who wrote to you about your request';

  @override
  String blockedOn(String date) {
    return 'Blocked on $date';
  }

  @override
  String get blockedSeeMessages => 'See messages';

  @override
  String get unblockButton => 'Unblock';

  @override
  String get unblockConfirmTitle => 'Unblock this person?';

  @override
  String get unblockConfirmMessage =>
      'You can message each other again, unless they blocked you too. You will also see their ads in search again.';

  @override
  String get unblockDone => 'Unblocked.';

  @override
  String get inboxModerationListingPhotoTitle => 'A photo was removed from your listing';

  @override
  String get noPhoto => 'No photo available';

  @override
  String get historyPhotoRemoved => 'A moderator removed a photo';
}
