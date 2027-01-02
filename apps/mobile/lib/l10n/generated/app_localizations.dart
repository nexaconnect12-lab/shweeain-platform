import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:flutter/widgets.dart';
import 'package:material_ui/material_ui.dart' show GlobalMaterialLocalizations;
import 'package:intl/intl.dart' as intl;

import 'app_localizations_en.dart';
import 'app_localizations_my.dart';

// ignore_for_file: type=lint

/// Callers can lookup localized strings with an instance of AppLocalizations
/// returned by `AppLocalizations.of(context)`.
///
/// Applications need to include `AppLocalizations.delegate()` in their app's
/// `localizationDelegates` list, and the locales they support in the app's
/// `supportedLocales` list. For example:
///
/// ```dart
/// import 'generated/app_localizations.dart';
///
/// return MaterialApp(
///   localizationsDelegates: AppLocalizations.localizationsDelegates,
///   supportedLocales: AppLocalizations.supportedLocales,
///   home: MyApplicationHome(),
/// );
/// ```
///
/// ## Update pubspec.yaml
///
/// Please make sure to update your pubspec.yaml to include the following
/// packages:
///
/// ```yaml
/// dependencies:
///   # Internationalization support.
///   flutter_localizations:
///     sdk: flutter
///   intl: any # Use the pinned version from flutter_localizations
///
///   # Rest of dependencies
/// ```
///
/// ## iOS Applications
///
/// iOS applications define key application metadata, including supported
/// locales, in an Info.plist file that is built into the application bundle.
/// To configure the locales supported by your app, you’ll need to edit this
/// file.
///
/// First, open your project’s ios/Runner.xcworkspace Xcode workspace file.
/// Then, in the Project Navigator, open the Info.plist file under the Runner
/// project’s Runner folder.
///
/// Next, select the Information Property List item, select Add Item from the
/// Editor menu, then select Localizations from the pop-up menu.
///
/// Select and expand the newly-created Localizations item then, for each
/// locale your application supports, add a new item and select the locale
/// you wish to add from the pop-up menu in the Value field. This list should
/// be consistent with the languages listed in the AppLocalizations.supportedLocales
/// property.
abstract class AppLocalizations {
  AppLocalizations(String locale) : localeName = intl.Intl.canonicalizedLocale(locale.toString());

  final String localeName;

  static AppLocalizations of(BuildContext context) {
    return Localizations.of<AppLocalizations>(context, AppLocalizations)!;
  }

  static const LocalizationsDelegate<AppLocalizations> delegate = _AppLocalizationsDelegate();

  /// A list of this localizations delegate along with the default localizations
  /// delegates.
  ///
  /// Returns a list of localizations delegates containing this delegate along with
  /// GlobalMaterialLocalizations.delegates.
  ///
  /// Additional delegates can be added by appending to this list in
  /// MaterialApp. This list does not have to be used at all if a custom list
  /// of delegates is preferred or required.
  static const List<LocalizationsDelegate<dynamic>> localizationsDelegates = <LocalizationsDelegate<dynamic>>[
    delegate,
    ...GlobalMaterialLocalizations.delegates,
  ];

  /// A list of this localizations delegate's supported locales.
  static const List<Locale> supportedLocales = <Locale>[Locale('en'), Locale('my')];

  /// No description provided for @appTitle.
  ///
  /// In en, this message translates to:
  /// **'TohEain'**
  String get appTitle;

  /// No description provided for @tabSearch.
  ///
  /// In en, this message translates to:
  /// **'Search'**
  String get tabSearch;

  /// No description provided for @tabSaved.
  ///
  /// In en, this message translates to:
  /// **'Saved'**
  String get tabSaved;

  /// No description provided for @tabPost.
  ///
  /// In en, this message translates to:
  /// **'Post'**
  String get tabPost;

  /// No description provided for @tabMessages.
  ///
  /// In en, this message translates to:
  /// **'Messages'**
  String get tabMessages;

  /// No description provided for @tabAccount.
  ///
  /// In en, this message translates to:
  /// **'Account'**
  String get tabAccount;

  /// No description provided for @searchTitle.
  ///
  /// In en, this message translates to:
  /// **'Find a room'**
  String get searchTitle;

  /// No description provided for @savedTitle.
  ///
  /// In en, this message translates to:
  /// **'Saved'**
  String get savedTitle;

  /// No description provided for @postTitle.
  ///
  /// In en, this message translates to:
  /// **'Post an ad'**
  String get postTitle;

  /// No description provided for @messagesTitle.
  ///
  /// In en, this message translates to:
  /// **'Messages'**
  String get messagesTitle;

  /// No description provided for @accountTitle.
  ///
  /// In en, this message translates to:
  /// **'Account'**
  String get accountTitle;

  /// No description provided for @comingSoonTitle.
  ///
  /// In en, this message translates to:
  /// **'Coming soon'**
  String get comingSoonTitle;

  /// No description provided for @comingSoonMessage.
  ///
  /// In en, this message translates to:
  /// **'This part of the app is still being built.'**
  String get comingSoonMessage;

  /// No description provided for @languageTitle.
  ///
  /// In en, this message translates to:
  /// **'Language'**
  String get languageTitle;

  /// No description provided for @languageSystem.
  ///
  /// In en, this message translates to:
  /// **'Same as the phone'**
  String get languageSystem;

  /// No description provided for @languageEnglish.
  ///
  /// In en, this message translates to:
  /// **'English'**
  String get languageEnglish;

  /// No description provided for @languageMyanmar.
  ///
  /// In en, this message translates to:
  /// **'မြန်မာ'**
  String get languageMyanmar;

  /// No description provided for @appearanceTitle.
  ///
  /// In en, this message translates to:
  /// **'Appearance'**
  String get appearanceTitle;

  /// No description provided for @appearanceSystem.
  ///
  /// In en, this message translates to:
  /// **'Same as the phone'**
  String get appearanceSystem;

  /// No description provided for @appearanceLight.
  ///
  /// In en, this message translates to:
  /// **'Light'**
  String get appearanceLight;

  /// No description provided for @appearanceDark.
  ///
  /// In en, this message translates to:
  /// **'Dark'**
  String get appearanceDark;

  /// No description provided for @galleryTitle.
  ///
  /// In en, this message translates to:
  /// **'Design system'**
  String get galleryTitle;

  /// No description provided for @galleryOpen.
  ///
  /// In en, this message translates to:
  /// **'Colours, text styles and components'**
  String get galleryOpen;

  /// No description provided for @galleryColours.
  ///
  /// In en, this message translates to:
  /// **'Colours'**
  String get galleryColours;

  /// No description provided for @galleryTypography.
  ///
  /// In en, this message translates to:
  /// **'Text styles'**
  String get galleryTypography;

  /// No description provided for @galleryButtons.
  ///
  /// In en, this message translates to:
  /// **'Buttons'**
  String get galleryButtons;

  /// No description provided for @galleryInputs.
  ///
  /// In en, this message translates to:
  /// **'Inputs'**
  String get galleryInputs;

  /// No description provided for @galleryChips.
  ///
  /// In en, this message translates to:
  /// **'Choices'**
  String get galleryChips;

  /// No description provided for @galleryBadges.
  ///
  /// In en, this message translates to:
  /// **'Verification badges'**
  String get galleryBadges;

  /// No description provided for @galleryPrices.
  ///
  /// In en, this message translates to:
  /// **'Prices'**
  String get galleryPrices;

  /// No description provided for @galleryFacts.
  ///
  /// In en, this message translates to:
  /// **'Facts'**
  String get galleryFacts;

  /// No description provided for @galleryDistances.
  ///
  /// In en, this message translates to:
  /// **'Distances'**
  String get galleryDistances;

  /// No description provided for @galleryCards.
  ///
  /// In en, this message translates to:
  /// **'Listing cards'**
  String get galleryCards;

  /// No description provided for @galleryEmptyState.
  ///
  /// In en, this message translates to:
  /// **'Empty state'**
  String get galleryEmptyState;

  /// No description provided for @galleryAdaptive.
  ///
  /// In en, this message translates to:
  /// **'Platform controls'**
  String get galleryAdaptive;

  /// No description provided for @sampleSearchButton.
  ///
  /// In en, this message translates to:
  /// **'Search rooms'**
  String get sampleSearchButton;

  /// No description provided for @sampleSaveButton.
  ///
  /// In en, this message translates to:
  /// **'Save search'**
  String get sampleSaveButton;

  /// No description provided for @sampleResetButton.
  ///
  /// In en, this message translates to:
  /// **'Reset filters'**
  String get sampleResetButton;

  /// No description provided for @sampleBudgetLabel.
  ///
  /// In en, this message translates to:
  /// **'Monthly budget (S\$)'**
  String get sampleBudgetLabel;

  /// No description provided for @sampleBudgetHelper.
  ///
  /// In en, this message translates to:
  /// **'Prices are only compared with the same pricing basis.'**
  String get sampleBudgetHelper;

  /// No description provided for @sampleBudgetError.
  ///
  /// In en, this message translates to:
  /// **'Enter a whole number, for example 900.'**
  String get sampleBudgetError;

  /// No description provided for @sampleCookingLabel.
  ///
  /// In en, this message translates to:
  /// **'Cooking allowed'**
  String get sampleCookingLabel;

  /// No description provided for @sampleDialogButton.
  ///
  /// In en, this message translates to:
  /// **'Show dialog'**
  String get sampleDialogButton;

  /// No description provided for @sampleDialogTitle.
  ///
  /// In en, this message translates to:
  /// **'Remove this saved search?'**
  String get sampleDialogTitle;

  /// No description provided for @sampleDialogMessage.
  ///
  /// In en, this message translates to:
  /// **'You can save it again at any time.'**
  String get sampleDialogMessage;

  /// No description provided for @dialogCancel.
  ///
  /// In en, this message translates to:
  /// **'Cancel'**
  String get dialogCancel;

  /// No description provided for @dialogRemove.
  ///
  /// In en, this message translates to:
  /// **'Remove'**
  String get dialogRemove;

  /// No description provided for @factRoomType.
  ///
  /// In en, this message translates to:
  /// **'Room type'**
  String get factRoomType;

  /// No description provided for @factAvailableFrom.
  ///
  /// In en, this message translates to:
  /// **'Available from'**
  String get factAvailableFrom;

  /// No description provided for @availableNow.
  ///
  /// In en, this message translates to:
  /// **'Available now'**
  String get availableNow;

  /// No description provided for @factCooking.
  ///
  /// In en, this message translates to:
  /// **'Cooking'**
  String get factCooking;

  /// No description provided for @valueAllowed.
  ///
  /// In en, this message translates to:
  /// **'Allowed'**
  String get valueAllowed;

  /// No description provided for @valueNotAllowed.
  ///
  /// In en, this message translates to:
  /// **'Not allowed'**
  String get valueNotAllowed;

  /// Shown when the advertiser did not give a value. Never replace an unknown value with zero or no.
  ///
  /// In en, this message translates to:
  /// **'Not stated'**
  String get notStated;

  /// No description provided for @roomTypeMaster.
  ///
  /// In en, this message translates to:
  /// **'Master room'**
  String get roomTypeMaster;

  /// No description provided for @roomTypeCommon.
  ///
  /// In en, this message translates to:
  /// **'Common room'**
  String get roomTypeCommon;

  /// No description provided for @pricePerMonth.
  ///
  /// In en, this message translates to:
  /// **'{price} / month'**
  String pricePerMonth(String price);

  /// No description provided for @basisPerPerson.
  ///
  /// In en, this message translates to:
  /// **'per person'**
  String get basisPerPerson;

  /// No description provided for @basisPerBed.
  ///
  /// In en, this message translates to:
  /// **'per bed'**
  String get basisPerBed;

  /// No description provided for @basisPerRoom.
  ///
  /// In en, this message translates to:
  /// **'whole room'**
  String get basisPerRoom;

  /// No description provided for @basisPerProperty.
  ///
  /// In en, this message translates to:
  /// **'whole unit'**
  String get basisPerProperty;

  /// Screen-reader label of a price.
  ///
  /// In en, this message translates to:
  /// **'{price} per month, {basis}'**
  String priceSemantics(String price, String basis);

  /// Straight-line distance, never walking distance.
  ///
  /// In en, this message translates to:
  /// **'About {meters} m (straight line)'**
  String distanceMeters(String meters);

  /// No description provided for @distanceKilometres.
  ///
  /// In en, this message translates to:
  /// **'About {kilometres} km (straight line)'**
  String distanceKilometres(String kilometres);

  /// No description provided for @nearestStation.
  ///
  /// In en, this message translates to:
  /// **'Nearest MRT: {station}'**
  String nearestStation(String station);

  /// No description provided for @stationOnMap.
  ///
  /// In en, this message translates to:
  /// **'Show on map'**
  String get stationOnMap;

  /// No description provided for @mapTitle.
  ///
  /// In en, this message translates to:
  /// **'Map'**
  String get mapTitle;

  /// No description provided for @mapOpen.
  ///
  /// In en, this message translates to:
  /// **'Open the map'**
  String get mapOpen;

  /// No description provided for @mapSearchHere.
  ///
  /// In en, this message translates to:
  /// **'Search this area'**
  String get mapSearchHere;

  /// No description provided for @mapAreaNote.
  ///
  /// In en, this message translates to:
  /// **'The circle shows roughly where the room is, not the exact home.'**
  String get mapAreaNote;

  /// No description provided for @mapRoughNote.
  ///
  /// In en, this message translates to:
  /// **'The prices stand roughly where the rooms are, not at the exact home.'**
  String get mapRoughNote;

  /// No description provided for @mapEmpty.
  ///
  /// In en, this message translates to:
  /// **'No rooms match here. Move the map or use fewer filters.'**
  String get mapEmpty;

  /// No description provided for @mapThisRoom.
  ///
  /// In en, this message translates to:
  /// **'This room'**
  String get mapThisRoom;

  /// No description provided for @mapNearbyNote.
  ///
  /// In en, this message translates to:
  /// **'The prices are other rooms.'**
  String get mapNearbyNote;

  /// No description provided for @mapNearbyEmpty.
  ///
  /// In en, this message translates to:
  /// **'No other rooms in this area. Move the map to look somewhere else.'**
  String get mapNearbyEmpty;

  /// No description provided for @mapNearbyFailed.
  ///
  /// In en, this message translates to:
  /// **'Other rooms could not be loaded.'**
  String get mapNearbyFailed;

  /// No description provided for @mapOnlyTown.
  ///
  /// In en, this message translates to:
  /// **'This ad names only the town, so its room is not on the map.'**
  String get mapOnlyTown;

  /// No description provided for @mapNotAll.
  ///
  /// In en, this message translates to:
  /// **'Only the first {count} rooms are shown. Zoom in and search the area to see more.'**
  String mapNotAll(int count);

  /// No description provided for @mapWithoutPlace.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =1{1 room is not on the map, because its ad names only the town.} other{{count} rooms are not on the map, because their ads name only the town.}}'**
  String mapWithoutPlace(int count);

  /// No description provided for @badgePhoneVerified.
  ///
  /// In en, this message translates to:
  /// **'Phone verified'**
  String get badgePhoneVerified;

  /// No description provided for @badgeEmailVerified.
  ///
  /// In en, this message translates to:
  /// **'Email verified'**
  String get badgeEmailVerified;

  /// No description provided for @badgeIdentityVerified.
  ///
  /// In en, this message translates to:
  /// **'Identity verified'**
  String get badgeIdentityVerified;

  /// No description provided for @badgeOwnershipVerified.
  ///
  /// In en, this message translates to:
  /// **'Ownership verified'**
  String get badgeOwnershipVerified;

  /// No description provided for @sampleListingComplete.
  ///
  /// In en, this message translates to:
  /// **'Common room near Synthetic Harbourside'**
  String get sampleListingComplete;

  /// No description provided for @sampleListingSparse.
  ///
  /// In en, this message translates to:
  /// **'Bed space in a shared room'**
  String get sampleListingSparse;

  /// No description provided for @notFoundTitle.
  ///
  /// In en, this message translates to:
  /// **'Page not found'**
  String get notFoundTitle;

  /// No description provided for @notFoundMessage.
  ///
  /// In en, this message translates to:
  /// **'This link does not lead to a page of the app.'**
  String get notFoundMessage;

  /// No description provided for @notFoundAction.
  ///
  /// In en, this message translates to:
  /// **'Go to search'**
  String get notFoundAction;

  /// No description provided for @emptySampleTitle.
  ///
  /// In en, this message translates to:
  /// **'No rooms match yet'**
  String get emptySampleTitle;

  /// No description provided for @emptySampleMessage.
  ///
  /// In en, this message translates to:
  /// **'Try a longer distance or fewer filters.'**
  String get emptySampleMessage;

  /// No description provided for @placeSearchLabel.
  ///
  /// In en, this message translates to:
  /// **'MRT station, area or postal code'**
  String get placeSearchLabel;

  /// No description provided for @postalSearchHint.
  ///
  /// In en, this message translates to:
  /// **'For example the postal code of your workplace or school. Rooms near it are shown, the nearest first.'**
  String get postalSearchHint;

  /// No description provided for @postalSearchUnavailable.
  ///
  /// In en, this message translates to:
  /// **'Postal codes cannot be looked up right now. Choose an MRT station or area, or try again later.'**
  String get postalSearchUnavailable;

  /// No description provided for @postalNear.
  ///
  /// In en, this message translates to:
  /// **'Near {code}'**
  String postalNear(String code);

  /// No description provided for @postalDistanceNote.
  ///
  /// In en, this message translates to:
  /// **'Straight-line distance from {code}, approximate'**
  String postalDistanceNote(String code);

  /// No description provided for @postalDistanceMeters.
  ///
  /// In en, this message translates to:
  /// **'About {meters} m from {code}'**
  String postalDistanceMeters(String meters, String code);

  /// No description provided for @postalDistanceKilometres.
  ///
  /// In en, this message translates to:
  /// **'About {km} km from {code}'**
  String postalDistanceKilometres(String km, String code);

  /// No description provided for @placeAnyNote.
  ///
  /// In en, this message translates to:
  /// **'Shows rooms that fit any one of the chosen places.'**
  String get placeAnyNote;

  /// No description provided for @sortNearestPoint.
  ///
  /// In en, this message translates to:
  /// **'Nearest to the postal code'**
  String get sortNearestPoint;

  /// No description provided for @placePickerTitle.
  ///
  /// In en, this message translates to:
  /// **'Where to search'**
  String get placePickerTitle;

  /// No description provided for @placeRecentTab.
  ///
  /// In en, this message translates to:
  /// **'Recent'**
  String get placeRecentTab;

  /// No description provided for @placeRecentEmpty.
  ///
  /// In en, this message translates to:
  /// **'Your searches will appear here.'**
  String get placeRecentEmpty;

  /// No description provided for @placeSavedTitle.
  ///
  /// In en, this message translates to:
  /// **'Saved searches'**
  String get placeSavedTitle;

  /// No description provided for @placeAnywhere.
  ///
  /// In en, this message translates to:
  /// **'All areas'**
  String get placeAnywhere;

  /// No description provided for @areaSearchHint.
  ///
  /// In en, this message translates to:
  /// **'Region or town name'**
  String get areaSearchHint;

  /// No description provided for @areaSearchEmpty.
  ///
  /// In en, this message translates to:
  /// **'No region or town with this name.'**
  String get areaSearchEmpty;

  /// No description provided for @homeContinueTitle.
  ///
  /// In en, this message translates to:
  /// **'Continue your search'**
  String get homeContinueTitle;

  /// No description provided for @homeNewestTitle.
  ///
  /// In en, this message translates to:
  /// **'Newest rooms'**
  String get homeNewestTitle;

  /// No description provided for @homeSeeAll.
  ///
  /// In en, this message translates to:
  /// **'See all rooms'**
  String get homeSeeAll;

  /// No description provided for @homeKept.
  ///
  /// In en, this message translates to:
  /// **'No connection. These rooms are from {time}. They may have changed or be gone.'**
  String homeKept(String time);

  /// No description provided for @similarRoomsTitle.
  ///
  /// In en, this message translates to:
  /// **'Similar rooms'**
  String get similarRoomsTitle;

  /// No description provided for @similarRoomsMore.
  ///
  /// In en, this message translates to:
  /// **'More rooms near {station}'**
  String similarRoomsMore(String station);

  /// No description provided for @homeEmpty.
  ///
  /// In en, this message translates to:
  /// **'No rooms yet. Please look again soon.'**
  String get homeEmpty;

  /// No description provided for @recentClear.
  ///
  /// In en, this message translates to:
  /// **'Clear'**
  String get recentClear;

  /// No description provided for @priceUpTo.
  ///
  /// In en, this message translates to:
  /// **'up to {price}'**
  String priceUpTo(String price);

  /// No description provided for @emptyFindRooms.
  ///
  /// In en, this message translates to:
  /// **'Look for rooms'**
  String get emptyFindRooms;

  /// No description provided for @readMore.
  ///
  /// In en, this message translates to:
  /// **'Read more'**
  String get readMore;

  /// No description provided for @showLess.
  ///
  /// In en, this message translates to:
  /// **'Show less'**
  String get showLess;

  /// No description provided for @stationsByLineTitle.
  ///
  /// In en, this message translates to:
  /// **'Stations by line'**
  String get stationsByLineTitle;

  /// No description provided for @stationWholeLine.
  ///
  /// In en, this message translates to:
  /// **'All stations of this line'**
  String get stationWholeLine;

  /// No description provided for @filterDepositAndFee.
  ///
  /// In en, this message translates to:
  /// **'Deposit and agent fee'**
  String get filterDepositAndFee;

  /// No description provided for @filterChosenCount.
  ///
  /// In en, this message translates to:
  /// **'{count} chosen'**
  String filterChosenCount(int count);

  /// No description provided for @priceFrom.
  ///
  /// In en, this message translates to:
  /// **'from {price}'**
  String priceFrom(String price);

  /// No description provided for @searchStationsShort.
  ///
  /// In en, this message translates to:
  /// **'MRT'**
  String get searchStationsShort;

  /// No description provided for @searchAreasShort.
  ///
  /// In en, this message translates to:
  /// **'Areas'**
  String get searchAreasShort;

  /// No description provided for @searchResultCount.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =1{1 room} other{{count} rooms}}'**
  String searchResultCount(int count);

  /// No description provided for @cardListedOn.
  ///
  /// In en, this message translates to:
  /// **'Listed {date}'**
  String cardListedOn(String date);

  /// No description provided for @cardPhotoCount.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =1{1 photo} other{{count} photos}}'**
  String cardPhotoCount(int count);

  /// No description provided for @areaPickerTitle.
  ///
  /// In en, this message translates to:
  /// **'Regions and towns'**
  String get areaPickerTitle;

  /// No description provided for @areaPickerHint.
  ///
  /// In en, this message translates to:
  /// **'A region includes all its towns.'**
  String get areaPickerHint;

  /// No description provided for @areaPickerEmpty.
  ///
  /// In en, this message translates to:
  /// **'No areas found.'**
  String get areaPickerEmpty;

  /// No description provided for @areaIncluded.
  ///
  /// In en, this message translates to:
  /// **'Included in the region'**
  String get areaIncluded;

  /// No description provided for @areaOrStationNote.
  ///
  /// In en, this message translates to:
  /// **'Shows rooms near a chosen station or in a chosen area.'**
  String get areaOrStationNote;

  /// No description provided for @areaLimit.
  ///
  /// In en, this message translates to:
  /// **'You can choose up to {count} areas.'**
  String areaLimit(int count);

  /// No description provided for @searchRemoveLocation.
  ///
  /// In en, this message translates to:
  /// **'Remove {name}'**
  String searchRemoveLocation(String name);

  /// No description provided for @searchDistanceAny.
  ///
  /// In en, this message translates to:
  /// **'Any (up to {km} km)'**
  String searchDistanceAny(String km);

  /// No description provided for @searchDistanceMeters.
  ///
  /// In en, this message translates to:
  /// **'Within {meters} m'**
  String searchDistanceMeters(String meters);

  /// No description provided for @searchDistanceKilometres.
  ///
  /// In en, this message translates to:
  /// **'Within {km} km'**
  String searchDistanceKilometres(String km);

  /// No description provided for @searchDistanceNote.
  ///
  /// In en, this message translates to:
  /// **'Straight-line distance from the station'**
  String get searchDistanceNote;

  /// No description provided for @searchFilters.
  ///
  /// In en, this message translates to:
  /// **'Filters'**
  String get searchFilters;

  /// No description provided for @searchFiltersActive.
  ///
  /// In en, this message translates to:
  /// **'Filters ({count})'**
  String searchFiltersActive(int count);

  /// No description provided for @searchSort.
  ///
  /// In en, this message translates to:
  /// **'Sort'**
  String get searchSort;

  /// No description provided for @sortBestMatch.
  ///
  /// In en, this message translates to:
  /// **'Best match'**
  String get sortBestMatch;

  /// No description provided for @sortPriceAsc.
  ///
  /// In en, this message translates to:
  /// **'Lowest price'**
  String get sortPriceAsc;

  /// No description provided for @sortPriceDesc.
  ///
  /// In en, this message translates to:
  /// **'Highest price'**
  String get sortPriceDesc;

  /// No description provided for @sortLowestMoveIn.
  ///
  /// In en, this message translates to:
  /// **'Lowest move-in cost'**
  String get sortLowestMoveIn;

  /// No description provided for @sortNearestMrt.
  ///
  /// In en, this message translates to:
  /// **'Nearest MRT'**
  String get sortNearestMrt;

  /// No description provided for @sortLatest.
  ///
  /// In en, this message translates to:
  /// **'Newest'**
  String get sortLatest;

  /// No description provided for @sortNeedsStation.
  ///
  /// In en, this message translates to:
  /// **'Choose a station first'**
  String get sortNeedsStation;

  /// No description provided for @searchEmptyTitle.
  ///
  /// In en, this message translates to:
  /// **'No rooms match'**
  String get searchEmptyTitle;

  /// No description provided for @searchEmptyMessage.
  ///
  /// In en, this message translates to:
  /// **'Try fewer filters, more stations or a longer distance.'**
  String get searchEmptyMessage;

  /// No description provided for @searchClearFilters.
  ///
  /// In en, this message translates to:
  /// **'Clear filters'**
  String get searchClearFilters;

  /// No description provided for @errorOfflineTitle.
  ///
  /// In en, this message translates to:
  /// **'No connection'**
  String get errorOfflineTitle;

  /// No description provided for @errorOfflineMessage.
  ///
  /// In en, this message translates to:
  /// **'Check your internet connection and try again.'**
  String get errorOfflineMessage;

  /// No description provided for @errorTimeoutMessage.
  ///
  /// In en, this message translates to:
  /// **'The server took too long to answer. Try again.'**
  String get errorTimeoutMessage;

  /// No description provided for @errorServerTitle.
  ///
  /// In en, this message translates to:
  /// **'Something went wrong'**
  String get errorServerTitle;

  /// No description provided for @errorServerMessage.
  ///
  /// In en, this message translates to:
  /// **'We could not load this. Try again in a moment.'**
  String get errorServerMessage;

  /// No description provided for @errorRateLimitedMessage.
  ///
  /// In en, this message translates to:
  /// **'Too many searches in a short time. Wait a minute, then try again.'**
  String get errorRateLimitedMessage;

  /// No description provided for @errorInvalidMessage.
  ///
  /// In en, this message translates to:
  /// **'The search could not run with these choices. Change the filters and try again.'**
  String get errorInvalidMessage;

  /// No description provided for @errorNotConfiguredTitle.
  ///
  /// In en, this message translates to:
  /// **'Search is not set up'**
  String get errorNotConfiguredTitle;

  /// No description provided for @errorNotConfiguredMessage.
  ///
  /// In en, this message translates to:
  /// **'This build of the app has no server address.'**
  String get errorNotConfiguredMessage;

  /// No description provided for @tryAgain.
  ///
  /// In en, this message translates to:
  /// **'Try again'**
  String get tryAgain;

  /// No description provided for @loading.
  ///
  /// In en, this message translates to:
  /// **'Loading'**
  String get loading;

  /// No description provided for @loadMoreFailed.
  ///
  /// In en, this message translates to:
  /// **'Could not load more rooms.'**
  String get loadMoreFailed;

  /// No description provided for @resultsEnd.
  ///
  /// In en, this message translates to:
  /// **'That is all the rooms for this search.'**
  String get resultsEnd;

  /// No description provided for @stationPickerTitle.
  ///
  /// In en, this message translates to:
  /// **'MRT stations and lines'**
  String get stationPickerTitle;

  /// No description provided for @stationSearchHint.
  ///
  /// In en, this message translates to:
  /// **'Station name or code'**
  String get stationSearchHint;

  /// No description provided for @stationSearchEmpty.
  ///
  /// In en, this message translates to:
  /// **'No stations found.'**
  String get stationSearchEmpty;

  /// No description provided for @stationSelectedTitle.
  ///
  /// In en, this message translates to:
  /// **'Selected'**
  String get stationSelectedTitle;

  /// No description provided for @stationInterchange.
  ///
  /// In en, this message translates to:
  /// **'Interchange'**
  String get stationInterchange;

  /// No description provided for @stationPickerDone.
  ///
  /// In en, this message translates to:
  /// **'Done'**
  String get stationPickerDone;

  /// No description provided for @stationLineLabel.
  ///
  /// In en, this message translates to:
  /// **'{code} line'**
  String stationLineLabel(String code);

  /// No description provided for @filtersUnknownNote.
  ///
  /// In en, this message translates to:
  /// **'When you choose a value, listings that do not state it are not shown.'**
  String get filtersUnknownNote;

  /// No description provided for @filterWords.
  ///
  /// In en, this message translates to:
  /// **'Search words'**
  String get filterWords;

  /// No description provided for @filterWordsHint.
  ///
  /// In en, this message translates to:
  /// **'Looks in the title, the town and the MRT stations near the room, for example \"condo\" or \"Bugis\".'**
  String get filterWordsHint;

  /// No description provided for @filterPrice.
  ///
  /// In en, this message translates to:
  /// **'Monthly price'**
  String get filterPrice;

  /// No description provided for @filterPriceBasisHelp.
  ///
  /// In en, this message translates to:
  /// **'Prices are only compared with the same basis. Choose what the price covers.'**
  String get filterPriceBasisHelp;

  /// No description provided for @filterPriceAny.
  ///
  /// In en, this message translates to:
  /// **'Any price'**
  String get filterPriceAny;

  /// No description provided for @filterPriceMin.
  ///
  /// In en, this message translates to:
  /// **'Minimum'**
  String get filterPriceMin;

  /// No description provided for @filterPriceMax.
  ///
  /// In en, this message translates to:
  /// **'Maximum'**
  String get filterPriceMax;

  /// No description provided for @filterWholeDollars.
  ///
  /// In en, this message translates to:
  /// **'Whole amounts only, for example 900'**
  String get filterWholeDollars;

  /// No description provided for @filterMinAboveMax.
  ///
  /// In en, this message translates to:
  /// **'The minimum is more than the maximum'**
  String get filterMinAboveMax;

  /// No description provided for @filterMaxDeposit.
  ///
  /// In en, this message translates to:
  /// **'Maximum deposit'**
  String get filterMaxDeposit;

  /// No description provided for @filterNoAgentFee.
  ///
  /// In en, this message translates to:
  /// **'No agent fee'**
  String get filterNoAgentFee;

  /// No description provided for @filterArrangement.
  ///
  /// In en, this message translates to:
  /// **'Rental arrangement'**
  String get filterArrangement;

  /// No description provided for @filterPropertyType.
  ///
  /// In en, this message translates to:
  /// **'Property type'**
  String get filterPropertyType;

  /// No description provided for @filterMoveIn.
  ///
  /// In en, this message translates to:
  /// **'Move in by'**
  String get filterMoveIn;

  /// No description provided for @filterPeople.
  ///
  /// In en, this message translates to:
  /// **'People'**
  String get filterPeople;

  /// No description provided for @filterAdvertiser.
  ///
  /// In en, this message translates to:
  /// **'Advertiser and photos'**
  String get filterAdvertiser;

  /// No description provided for @filterHasPhotos.
  ///
  /// In en, this message translates to:
  /// **'Only rooms with photos'**
  String get filterHasPhotos;

  /// No description provided for @filterMoveInAny.
  ///
  /// In en, this message translates to:
  /// **'Any date'**
  String get filterMoveInAny;

  /// No description provided for @filterMoveInChoose.
  ///
  /// In en, this message translates to:
  /// **'Choose a date'**
  String get filterMoveInChoose;

  /// No description provided for @filtersReset.
  ///
  /// In en, this message translates to:
  /// **'Reset'**
  String get filtersReset;

  /// No description provided for @filtersShowCount.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =0{No rooms match} =1{Show 1 room} other{Show {count} rooms}}'**
  String filtersShowCount(int count);

  /// No description provided for @filtersShow.
  ///
  /// In en, this message translates to:
  /// **'Show rooms'**
  String get filtersShow;

  /// No description provided for @roomTypeJunior.
  ///
  /// In en, this message translates to:
  /// **'Junior room'**
  String get roomTypeJunior;

  /// No description provided for @roomTypeStudy.
  ///
  /// In en, this message translates to:
  /// **'Study room'**
  String get roomTypeStudy;

  /// No description provided for @roomTypeStudio.
  ///
  /// In en, this message translates to:
  /// **'Studio'**
  String get roomTypeStudio;

  /// No description provided for @roomTypeUtility.
  ///
  /// In en, this message translates to:
  /// **'Utility room'**
  String get roomTypeUtility;

  /// No description provided for @roomTypeOther.
  ///
  /// In en, this message translates to:
  /// **'Other room'**
  String get roomTypeOther;

  /// No description provided for @arrangementWholeRoom.
  ///
  /// In en, this message translates to:
  /// **'Whole room'**
  String get arrangementWholeRoom;

  /// No description provided for @arrangementSharedRoom.
  ///
  /// In en, this message translates to:
  /// **'Shared room'**
  String get arrangementSharedRoom;

  /// No description provided for @arrangementBedSpace.
  ///
  /// In en, this message translates to:
  /// **'Bed space'**
  String get arrangementBedSpace;

  /// No description provided for @arrangementEntireProperty.
  ///
  /// In en, this message translates to:
  /// **'Entire property'**
  String get arrangementEntireProperty;

  /// No description provided for @propertyHdb.
  ///
  /// In en, this message translates to:
  /// **'HDB flat'**
  String get propertyHdb;

  /// No description provided for @propertyCondo.
  ///
  /// In en, this message translates to:
  /// **'Condo'**
  String get propertyCondo;

  /// No description provided for @propertyApartment.
  ///
  /// In en, this message translates to:
  /// **'Apartment'**
  String get propertyApartment;

  /// No description provided for @propertyLanded.
  ///
  /// In en, this message translates to:
  /// **'Landed house'**
  String get propertyLanded;

  /// No description provided for @propertyShophouse.
  ///
  /// In en, this message translates to:
  /// **'Shophouse'**
  String get propertyShophouse;

  /// No description provided for @propertyOther.
  ///
  /// In en, this message translates to:
  /// **'Other property'**
  String get propertyOther;

  /// No description provided for @cookingFull.
  ///
  /// In en, this message translates to:
  /// **'Full cooking'**
  String get cookingFull;

  /// No description provided for @cookingLight.
  ///
  /// In en, this message translates to:
  /// **'Light cooking'**
  String get cookingLight;

  /// No description provided for @cookingNone.
  ///
  /// In en, this message translates to:
  /// **'No cooking'**
  String get cookingNone;

  /// No description provided for @valueRestricted.
  ///
  /// In en, this message translates to:
  /// **'With limits'**
  String get valueRestricted;

  /// No description provided for @valueYes.
  ///
  /// In en, this message translates to:
  /// **'Yes'**
  String get valueYes;

  /// No description provided for @valueNo.
  ///
  /// In en, this message translates to:
  /// **'No'**
  String get valueNo;

  /// No description provided for @valueNone.
  ///
  /// In en, this message translates to:
  /// **'None'**
  String get valueNone;

  /// No description provided for @bathroomAttached.
  ///
  /// In en, this message translates to:
  /// **'Attached bathroom'**
  String get bathroomAttached;

  /// No description provided for @bathroomShared.
  ///
  /// In en, this message translates to:
  /// **'Shared bathroom'**
  String get bathroomShared;

  /// No description provided for @furnishingFull.
  ///
  /// In en, this message translates to:
  /// **'Fully furnished'**
  String get furnishingFull;

  /// No description provided for @furnishingPartial.
  ///
  /// In en, this message translates to:
  /// **'Partly furnished'**
  String get furnishingPartial;

  /// No description provided for @furnishingNone.
  ///
  /// In en, this message translates to:
  /// **'Unfurnished'**
  String get furnishingNone;

  /// No description provided for @bedSingle.
  ///
  /// In en, this message translates to:
  /// **'Single bed'**
  String get bedSingle;

  /// No description provided for @bedSuperSingle.
  ///
  /// In en, this message translates to:
  /// **'Super single bed'**
  String get bedSuperSingle;

  /// No description provided for @bedQueen.
  ///
  /// In en, this message translates to:
  /// **'Queen bed'**
  String get bedQueen;

  /// No description provided for @bedKing.
  ///
  /// In en, this message translates to:
  /// **'King bed'**
  String get bedKing;

  /// No description provided for @bedBunk.
  ///
  /// In en, this message translates to:
  /// **'Bunk bed'**
  String get bedBunk;

  /// No description provided for @bedNone.
  ///
  /// In en, this message translates to:
  /// **'No bed'**
  String get bedNone;

  /// No description provided for @flatRooms.
  ///
  /// In en, this message translates to:
  /// **'{count}-room flat'**
  String flatRooms(int count);

  /// No description provided for @flatExecutive.
  ///
  /// In en, this message translates to:
  /// **'Executive flat'**
  String get flatExecutive;

  /// No description provided for @flatJumbo.
  ///
  /// In en, this message translates to:
  /// **'Jumbo flat'**
  String get flatJumbo;

  /// No description provided for @badgeContactVerified.
  ///
  /// In en, this message translates to:
  /// **'Contact number confirmed'**
  String get badgeContactVerified;

  /// No description provided for @badgeContactVerifiedNote.
  ///
  /// In en, this message translates to:
  /// **'The advertiser confirmed a contact number of this ad with a code. We did not check the person or the room.'**
  String get badgeContactVerifiedNote;

  /// No description provided for @leaseTermsNotStated.
  ///
  /// In en, this message translates to:
  /// **'Lease terms not stated'**
  String get leaseTermsNotStated;

  /// No description provided for @detailUntitled.
  ///
  /// In en, this message translates to:
  /// **'Room for rent'**
  String get detailUntitled;

  /// No description provided for @detailShare.
  ///
  /// In en, this message translates to:
  /// **'Share'**
  String get detailShare;

  /// No description provided for @detailContact.
  ///
  /// In en, this message translates to:
  /// **'Contact the advertiser'**
  String get detailContact;

  /// No description provided for @agoNow.
  ///
  /// In en, this message translates to:
  /// **'just now'**
  String get agoNow;

  /// No description provided for @agoHours.
  ///
  /// In en, this message translates to:
  /// **'{count}h ago'**
  String agoHours(int count);

  /// No description provided for @agoDays.
  ///
  /// In en, this message translates to:
  /// **'{count}d ago'**
  String agoDays(int count);

  /// No description provided for @detailPosted.
  ///
  /// In en, this message translates to:
  /// **'Posted {date}'**
  String detailPosted(String date);

  /// The number people name an ad by, for example to support.
  ///
  /// In en, this message translates to:
  /// **'Ad number {number}'**
  String adNumber(String number);

  /// How often the ad was opened; shown only from about ten on.
  ///
  /// In en, this message translates to:
  /// **'Views: {count}'**
  String detailViews(String count);

  /// No description provided for @detailCosts.
  ///
  /// In en, this message translates to:
  /// **'Costs'**
  String get detailCosts;

  /// No description provided for @detailPlace.
  ///
  /// In en, this message translates to:
  /// **'The place'**
  String get detailPlace;

  /// No description provided for @detailRooms.
  ///
  /// In en, this message translates to:
  /// **'Rooms'**
  String get detailRooms;

  /// No description provided for @detailRules.
  ///
  /// In en, this message translates to:
  /// **'House rules'**
  String get detailRules;

  /// No description provided for @detailAbout.
  ///
  /// In en, this message translates to:
  /// **'About this place'**
  String get detailAbout;

  /// No description provided for @detailLocation.
  ///
  /// In en, this message translates to:
  /// **'Location'**
  String get detailLocation;

  /// No description provided for @detailLocationNote.
  ///
  /// In en, this message translates to:
  /// **'The advertiser shares the exact address when you contact them.'**
  String get detailLocationNote;

  /// No description provided for @detailNoDescription.
  ///
  /// In en, this message translates to:
  /// **'The advertiser did not write a description.'**
  String get detailNoDescription;

  /// No description provided for @detailGoneTitle.
  ///
  /// In en, this message translates to:
  /// **'This room is no longer available'**
  String get detailGoneTitle;

  /// No description provided for @detailGoneMessage.
  ///
  /// In en, this message translates to:
  /// **'It may have been rented. Go back to see other rooms.'**
  String get detailGoneMessage;

  /// No description provided for @detailNotFoundTitle.
  ///
  /// In en, this message translates to:
  /// **'Room not found'**
  String get detailNotFoundTitle;

  /// No description provided for @detailNotFoundMessage.
  ///
  /// In en, this message translates to:
  /// **'This listing does not exist or is not public.'**
  String get detailNotFoundMessage;

  /// No description provided for @detailBack.
  ///
  /// In en, this message translates to:
  /// **'Back to results'**
  String get detailBack;

  /// No description provided for @detailRoomNumber.
  ///
  /// In en, this message translates to:
  /// **'Room {number}'**
  String detailRoomNumber(int number);

  /// No description provided for @factDeposit.
  ///
  /// In en, this message translates to:
  /// **'Deposit'**
  String get factDeposit;

  /// No description provided for @depositAbout.
  ///
  /// In en, this message translates to:
  /// **'About {amount}'**
  String depositAbout(String amount);

  /// No description provided for @depositMonths.
  ///
  /// In en, this message translates to:
  /// **'{months} months of rent'**
  String depositMonths(String months);

  /// No description provided for @factAgentFee.
  ///
  /// In en, this message translates to:
  /// **'Agent fee'**
  String get factAgentFee;

  /// No description provided for @factUtilities.
  ///
  /// In en, this message translates to:
  /// **'Utilities'**
  String get factUtilities;

  /// No description provided for @utilitiesIncluded.
  ///
  /// In en, this message translates to:
  /// **'Included'**
  String get utilitiesIncluded;

  /// No description provided for @utilitiesSeparate.
  ///
  /// In en, this message translates to:
  /// **'Paid separately'**
  String get utilitiesSeparate;

  /// No description provided for @utilitiesSeparateAmount.
  ///
  /// In en, this message translates to:
  /// **'About {amount} a month, paid separately'**
  String utilitiesSeparateAmount(String amount);

  /// No description provided for @factLease.
  ///
  /// In en, this message translates to:
  /// **'Lease'**
  String get factLease;

  /// No description provided for @leaseMin.
  ///
  /// In en, this message translates to:
  /// **'{months, plural, =1{At least 1 month} other{At least {months} months}}'**
  String leaseMin(int months);

  /// No description provided for @leaseMax.
  ///
  /// In en, this message translates to:
  /// **'{months, plural, =1{Up to 1 month} other{Up to {months} months}}'**
  String leaseMax(int months);

  /// No description provided for @leaseRange.
  ///
  /// In en, this message translates to:
  /// **'{min} to {max} months'**
  String leaseRange(int min, int max);

  /// No description provided for @factOccupancy.
  ///
  /// In en, this message translates to:
  /// **'People living there'**
  String get factOccupancy;

  /// No description provided for @occupancyValue.
  ///
  /// In en, this message translates to:
  /// **'{current} of {max}'**
  String occupancyValue(int current, int max);

  /// No description provided for @factSpaces.
  ///
  /// In en, this message translates to:
  /// **'Spaces available'**
  String get factSpaces;

  /// No description provided for @factFlatType.
  ///
  /// In en, this message translates to:
  /// **'Flat type'**
  String get factFlatType;

  /// No description provided for @factFloorArea.
  ///
  /// In en, this message translates to:
  /// **'Floor area'**
  String get factFloorArea;

  /// No description provided for @floorAreaValue.
  ///
  /// In en, this message translates to:
  /// **'{area} sq m'**
  String floorAreaValue(String area);

  /// No description provided for @factOwnerStaying.
  ///
  /// In en, this message translates to:
  /// **'Owner lives there'**
  String get factOwnerStaying;

  /// No description provided for @factBathroom.
  ///
  /// In en, this message translates to:
  /// **'Bathroom'**
  String get factBathroom;

  /// No description provided for @factBed.
  ///
  /// In en, this message translates to:
  /// **'Bed'**
  String get factBed;

  /// No description provided for @factFurnishing.
  ///
  /// In en, this message translates to:
  /// **'Furnishing'**
  String get factFurnishing;

  /// No description provided for @factMaxOccupancy.
  ///
  /// In en, this message translates to:
  /// **'Up to'**
  String get factMaxOccupancy;

  /// No description provided for @peopleCount.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =1{1 person} other{{count} people}}'**
  String peopleCount(int count);

  /// No description provided for @factSmoking.
  ///
  /// In en, this message translates to:
  /// **'Smoking'**
  String get factSmoking;

  /// No description provided for @factVisitors.
  ///
  /// In en, this message translates to:
  /// **'Visitors'**
  String get factVisitors;

  /// No description provided for @factPets.
  ///
  /// In en, this message translates to:
  /// **'Pets'**
  String get factPets;

  /// No description provided for @factLastConfirmed.
  ///
  /// In en, this message translates to:
  /// **'Availability confirmed'**
  String get factLastConfirmed;

  /// No description provided for @shareText.
  ///
  /// In en, this message translates to:
  /// **'{title}, {price} a month ({basis})'**
  String shareText(String title, String price, String basis);

  /// No description provided for @sortNeedsPriceBasis.
  ///
  /// In en, this message translates to:
  /// **'Choose a price basis in Filters first'**
  String get sortNeedsPriceBasis;

  /// No description provided for @loadMoreButton.
  ///
  /// In en, this message translates to:
  /// **'Show more rooms'**
  String get loadMoreButton;

  /// No description provided for @resultsChanged.
  ///
  /// In en, this message translates to:
  /// **'The results changed while you were scrolling.'**
  String get resultsChanged;

  /// No description provided for @searchAgain.
  ///
  /// In en, this message translates to:
  /// **'Search again'**
  String get searchAgain;

  /// No description provided for @stationLimit.
  ///
  /// In en, this message translates to:
  /// **'You can choose up to {stations} stations and {lines} lines.'**
  String stationLimit(int stations, int lines);

  /// No description provided for @depositOneMonth.
  ///
  /// In en, this message translates to:
  /// **'1 month of rent'**
  String get depositOneMonth;

  /// No description provided for @accountSignInTitle.
  ///
  /// In en, this message translates to:
  /// **'Sign in to TohEain'**
  String get accountSignInTitle;

  /// No description provided for @accountSignInMessage.
  ///
  /// In en, this message translates to:
  /// **'Sign in to post rooms and set up your advertiser profile.'**
  String get accountSignInMessage;

  /// No description provided for @signInButton.
  ///
  /// In en, this message translates to:
  /// **'Sign in'**
  String get signInButton;

  /// No description provided for @signOutButton.
  ///
  /// In en, this message translates to:
  /// **'Sign out'**
  String get signOutButton;

  /// No description provided for @signedInTitle.
  ///
  /// In en, this message translates to:
  /// **'You are signed in'**
  String get signedInTitle;

  /// No description provided for @signInUnavailable.
  ///
  /// In en, this message translates to:
  /// **'Signing in did not work. Check your connection and try again.'**
  String get signInUnavailable;

  /// No description provided for @sessionEnded.
  ///
  /// In en, this message translates to:
  /// **'You were signed out. Sign in again to continue.'**
  String get sessionEnded;

  /// No description provided for @signInNotConfigured.
  ///
  /// In en, this message translates to:
  /// **'Sign-in is not set up in this build of the app.'**
  String get signInNotConfigured;

  /// No description provided for @signOutConfirmTitle.
  ///
  /// In en, this message translates to:
  /// **'Sign out?'**
  String get signOutConfirmTitle;

  /// No description provided for @signOutConfirmMessage.
  ///
  /// In en, this message translates to:
  /// **'You will need to sign in again to post or manage rooms.'**
  String get signOutConfirmMessage;

  /// No description provided for @accountSectionAccount.
  ///
  /// In en, this message translates to:
  /// **'Account'**
  String get accountSectionAccount;

  /// No description provided for @advertiserProfileTitle.
  ///
  /// In en, this message translates to:
  /// **'Advertiser profile'**
  String get advertiserProfileTitle;

  /// No description provided for @advertiserProfileSubtitle.
  ///
  /// In en, this message translates to:
  /// **'Set this up before you post a room'**
  String get advertiserProfileSubtitle;

  /// No description provided for @signInRequiredMessage.
  ///
  /// In en, this message translates to:
  /// **'Sign in to set up your advertiser profile.'**
  String get signInRequiredMessage;

  /// No description provided for @advertiserIntro.
  ///
  /// In en, this message translates to:
  /// **'Tell tenants who is advertising. You need this before you can post a room.'**
  String get advertiserIntro;

  /// No description provided for @advertiserTypeTitle.
  ///
  /// In en, this message translates to:
  /// **'Who is advertising?'**
  String get advertiserTypeTitle;

  /// No description provided for @advertiserTypeOwner.
  ///
  /// In en, this message translates to:
  /// **'Owner'**
  String get advertiserTypeOwner;

  /// No description provided for @advertiserTypeOwnerHint.
  ///
  /// In en, this message translates to:
  /// **'You own the place.'**
  String get advertiserTypeOwnerHint;

  /// No description provided for @advertiserTypeTenant.
  ///
  /// In en, this message translates to:
  /// **'Main tenant'**
  String get advertiserTypeTenant;

  /// No description provided for @advertiserTypeTenantHint.
  ///
  /// In en, this message translates to:
  /// **'You rent the place, and the owner allows you to rent out rooms.'**
  String get advertiserTypeTenantHint;

  /// No description provided for @advertiserTypeAgent.
  ///
  /// In en, this message translates to:
  /// **'Property agent'**
  String get advertiserTypeAgent;

  /// No description provided for @advertiserTypeAgentHint.
  ///
  /// In en, this message translates to:
  /// **'You are registered with the Council for Estate Agencies (CEA).'**
  String get advertiserTypeAgentHint;

  /// No description provided for @ceaNumberLabel.
  ///
  /// In en, this message translates to:
  /// **'CEA registration number'**
  String get ceaNumberLabel;

  /// No description provided for @ceaNumberHelp.
  ///
  /// In en, this message translates to:
  /// **'For example R123456A. Your ads show it as declared by you: TohEain does not check it against the CEA register yet.'**
  String get ceaNumberHelp;

  /// No description provided for @ceaNumberInvalid.
  ///
  /// In en, this message translates to:
  /// **'Enter a number like R123456A or L1234567A.'**
  String get ceaNumberInvalid;

  /// No description provided for @ceaNumberDeclared.
  ///
  /// In en, this message translates to:
  /// **'CEA {number} (declared by the agent)'**
  String ceaNumberDeclared(String number);

  /// No description provided for @saveButton.
  ///
  /// In en, this message translates to:
  /// **'Save'**
  String get saveButton;

  /// No description provided for @changeButton.
  ///
  /// In en, this message translates to:
  /// **'Change'**
  String get changeButton;

  /// No description provided for @declarationsTitle.
  ///
  /// In en, this message translates to:
  /// **'Declarations'**
  String get declarationsTitle;

  /// No description provided for @declarationsAccepted.
  ///
  /// In en, this message translates to:
  /// **'Accepted'**
  String get declarationsAccepted;

  /// No description provided for @declarationsNeeded.
  ///
  /// In en, this message translates to:
  /// **'Read and accept them before you post.'**
  String get declarationsNeeded;

  /// No description provided for @declarationsUpdated.
  ///
  /// In en, this message translates to:
  /// **'The declarations have changed. Read and accept the new version.'**
  String get declarationsUpdated;

  /// No description provided for @declarationsIntro.
  ///
  /// In en, this message translates to:
  /// **'These are your own statements. TohEain does not check ownership.'**
  String get declarationsIntro;

  /// No description provided for @declarationsAgree.
  ///
  /// In en, this message translates to:
  /// **'I have read these statements and they are true.'**
  String get declarationsAgree;

  /// No description provided for @declarationsAccept.
  ///
  /// In en, this message translates to:
  /// **'Accept'**
  String get declarationsAccept;

  /// No description provided for @declarationsOpen.
  ///
  /// In en, this message translates to:
  /// **'Read and accept'**
  String get declarationsOpen;

  /// No description provided for @contactsTitle.
  ///
  /// In en, this message translates to:
  /// **'Contact details'**
  String get contactsTitle;

  /// No description provided for @contactsIntro.
  ///
  /// In en, this message translates to:
  /// **'Tenants can always message you in the app. Add a phone number or messaging account if you also want to be reached there.'**
  String get contactsIntro;

  /// No description provided for @contactAdd.
  ///
  /// In en, this message translates to:
  /// **'Add contact'**
  String get contactAdd;

  /// No description provided for @contactKindPhone.
  ///
  /// In en, this message translates to:
  /// **'Phone'**
  String get contactKindPhone;

  /// No description provided for @contactKindLabel.
  ///
  /// In en, this message translates to:
  /// **'Type'**
  String get contactKindLabel;

  /// No description provided for @contactValuePhoneLabel.
  ///
  /// In en, this message translates to:
  /// **'Number with country code'**
  String get contactValuePhoneLabel;

  /// No description provided for @contactValuePhoneHelp.
  ///
  /// In en, this message translates to:
  /// **'For example +65 9123 4567. Singapore numbers can be entered without +65.'**
  String get contactValuePhoneHelp;

  /// No description provided for @contactValueTelegramLabel.
  ///
  /// In en, this message translates to:
  /// **'Telegram user name'**
  String get contactValueTelegramLabel;

  /// No description provided for @contactShowOnListings.
  ///
  /// In en, this message translates to:
  /// **'Show on my listings'**
  String get contactShowOnListings;

  /// No description provided for @contactShowOnListingsHint.
  ///
  /// In en, this message translates to:
  /// **'Tenants see this contact on your ads once it is confirmed. You can change this at any time.'**
  String get contactShowOnListingsHint;

  /// No description provided for @contactHidden.
  ///
  /// In en, this message translates to:
  /// **'Not shown on listings'**
  String get contactHidden;

  /// No description provided for @contactVerify.
  ///
  /// In en, this message translates to:
  /// **'Verify'**
  String get contactVerify;

  /// No description provided for @contactNotVerifiable.
  ///
  /// In en, this message translates to:
  /// **'Cannot be verified yet'**
  String get contactNotVerifiable;

  /// No description provided for @contactRemove.
  ///
  /// In en, this message translates to:
  /// **'Remove'**
  String get contactRemove;

  /// No description provided for @contactRemoveConfirmTitle.
  ///
  /// In en, this message translates to:
  /// **'Remove this contact?'**
  String get contactRemoveConfirmTitle;

  /// No description provided for @contactRemoveConfirmMessage.
  ///
  /// In en, this message translates to:
  /// **'It will no longer be shown on your listings.'**
  String get contactRemoveConfirmMessage;

  /// No description provided for @contactExists.
  ///
  /// In en, this message translates to:
  /// **'You have already added this contact.'**
  String get contactExists;

  /// No description provided for @contactLimit.
  ///
  /// In en, this message translates to:
  /// **'You cannot add more contacts.'**
  String get contactLimit;

  /// No description provided for @contactValueInvalid.
  ///
  /// In en, this message translates to:
  /// **'Check the number or user name.'**
  String get contactValueInvalid;

  /// No description provided for @contactsEmpty.
  ///
  /// In en, this message translates to:
  /// **'No contact details yet.'**
  String get contactsEmpty;

  /// No description provided for @verifyTitle.
  ///
  /// In en, this message translates to:
  /// **'Verify contact'**
  String get verifyTitle;

  /// No description provided for @verifyIntro.
  ///
  /// In en, this message translates to:
  /// **'We will send a 6-digit code to {value}.'**
  String verifyIntro(String value);

  /// No description provided for @verifySend.
  ///
  /// In en, this message translates to:
  /// **'Send code'**
  String get verifySend;

  /// No description provided for @verifyResend.
  ///
  /// In en, this message translates to:
  /// **'Send a new code'**
  String get verifyResend;

  /// No description provided for @verifyResendIn.
  ///
  /// In en, this message translates to:
  /// **'New code possible in {seconds} s'**
  String verifyResendIn(int seconds);

  /// No description provided for @verifyCodeLabel.
  ///
  /// In en, this message translates to:
  /// **'6-digit code'**
  String get verifyCodeLabel;

  /// No description provided for @verifyConfirm.
  ///
  /// In en, this message translates to:
  /// **'Confirm'**
  String get verifyConfirm;

  /// No description provided for @verifySent.
  ///
  /// In en, this message translates to:
  /// **'Code sent. Enter it before {time}.'**
  String verifySent(String time);

  /// No description provided for @verifyDone.
  ///
  /// In en, this message translates to:
  /// **'Contact verified'**
  String get verifyDone;

  /// No description provided for @codeWrong.
  ///
  /// In en, this message translates to:
  /// **'That code is not right.'**
  String get codeWrong;

  /// No description provided for @codeExpired.
  ///
  /// In en, this message translates to:
  /// **'The code has expired. Ask for a new one.'**
  String get codeExpired;

  /// No description provided for @codeAttempts.
  ///
  /// In en, this message translates to:
  /// **'Too many wrong codes. Ask for a new one.'**
  String get codeAttempts;

  /// No description provided for @codeCooldown.
  ///
  /// In en, this message translates to:
  /// **'Wait a moment before asking for another code.'**
  String get codeCooldown;

  /// No description provided for @codeLimit.
  ///
  /// In en, this message translates to:
  /// **'Too many codes today. Try again tomorrow.'**
  String get codeLimit;

  /// No description provided for @codeUnavailable.
  ///
  /// In en, this message translates to:
  /// **'Codes cannot be sent at the moment. Try again later.'**
  String get codeUnavailable;

  /// A code was requested for a phone number whose country code is not in the supported list.
  ///
  /// In en, this message translates to:
  /// **'Codes cannot be sent to numbers in this country yet.'**
  String get codeCountryUnsupported;

  /// No description provided for @readyTitle.
  ///
  /// In en, this message translates to:
  /// **'Ready to post'**
  String get readyTitle;

  /// No description provided for @readyMessage.
  ///
  /// In en, this message translates to:
  /// **'Your advertiser profile is complete. You can post rooms from the Post tab.'**
  String get readyMessage;

  /// No description provided for @notReadyTitle.
  ///
  /// In en, this message translates to:
  /// **'Before you post'**
  String get notReadyTitle;

  /// No description provided for @notReadyDeclarations.
  ///
  /// In en, this message translates to:
  /// **'Accept the declarations.'**
  String get notReadyDeclarations;

  /// The declarations are accepted, but a planned deletion or a suspension stops publishing. Uses the texts of deleteAccountCancel and accountDataTitle.
  ///
  /// In en, this message translates to:
  /// **'Your account cannot post right now. If you asked to delete it, choose Keep my account under Your data.'**
  String get notReadyRestricted;

  /// No description provided for @contactVerifiedHint.
  ///
  /// In en, this message translates to:
  /// **'Your ads show this badge when they offer a contact that you confirmed and show.'**
  String get contactVerifiedHint;

  /// No description provided for @contactUnverifiedHint.
  ///
  /// In en, this message translates to:
  /// **'Tenants see a contact only after you confirm it with a code. Ads that offer it then also show a badge.'**
  String get contactUnverifiedHint;

  /// No description provided for @contactChecksUnavailable.
  ///
  /// In en, this message translates to:
  /// **'We cannot check phone numbers yet, so tenants do not see these contacts. They can message you in the app.'**
  String get contactChecksUnavailable;

  /// No description provided for @actionFailed.
  ///
  /// In en, this message translates to:
  /// **'That did not work. Try again.'**
  String get actionFailed;

  /// No description provided for @detailAdvertiser.
  ///
  /// In en, this message translates to:
  /// **'Posted by'**
  String get detailAdvertiser;

  /// No description provided for @wizardStepLocation.
  ///
  /// In en, this message translates to:
  /// **'Where is it?'**
  String get wizardStepLocation;

  /// No description provided for @wizardStepProperty.
  ///
  /// In en, this message translates to:
  /// **'The home'**
  String get wizardStepProperty;

  /// No description provided for @wizardStepRooms.
  ///
  /// In en, this message translates to:
  /// **'Rooms'**
  String get wizardStepRooms;

  /// No description provided for @wizardStepOffer.
  ///
  /// In en, this message translates to:
  /// **'Rent and costs'**
  String get wizardStepOffer;

  /// No description provided for @wizardStepMoveIn.
  ///
  /// In en, this message translates to:
  /// **'Move-in and rules'**
  String get wizardStepMoveIn;

  /// No description provided for @wizardStepAmenities.
  ///
  /// In en, this message translates to:
  /// **'Amenities'**
  String get wizardStepAmenities;

  /// No description provided for @amenitiesIntro.
  ///
  /// In en, this message translates to:
  /// **'Tick what the home has, or skip this. What you do not tick is shown as not stated, never as missing.'**
  String get amenitiesIntro;

  /// No description provided for @amenitiesFilterHelp.
  ///
  /// In en, this message translates to:
  /// **'Only rooms that state everything you choose are shown.'**
  String get amenitiesFilterHelp;

  /// No description provided for @amenitiesDetailNote.
  ///
  /// In en, this message translates to:
  /// **'Ask the advertiser about anything not listed here.'**
  String get amenitiesDetailNote;

  /// No description provided for @amenitiesLoadFailed.
  ///
  /// In en, this message translates to:
  /// **'The amenities could not be loaded.'**
  String get amenitiesLoadFailed;

  /// No description provided for @amenitiesMax.
  ///
  /// In en, this message translates to:
  /// **'You can choose at most {count}.'**
  String amenitiesMax(int count);

  /// No description provided for @amenityRetired.
  ///
  /// In en, this message translates to:
  /// **'{name} (no longer offered)'**
  String amenityRetired(String name);

  /// No description provided for @problemAmenityRetired.
  ///
  /// In en, this message translates to:
  /// **'An amenity is no longer offered. Remove it under Amenities.'**
  String get problemAmenityRetired;

  /// No description provided for @wizardStepPhotos.
  ///
  /// In en, this message translates to:
  /// **'Photos'**
  String get wizardStepPhotos;

  /// No description provided for @wizardStepText.
  ///
  /// In en, this message translates to:
  /// **'Title and description'**
  String get wizardStepText;

  /// No description provided for @wizardStepContact.
  ///
  /// In en, this message translates to:
  /// **'Contact'**
  String get wizardStepContact;

  /// No description provided for @wizardStepPreview.
  ///
  /// In en, this message translates to:
  /// **'Check and publish'**
  String get wizardStepPreview;

  /// No description provided for @wizardProgress.
  ///
  /// In en, this message translates to:
  /// **'Step {current} of {total}'**
  String wizardProgress(int current, int total);

  /// No description provided for @wizardBack.
  ///
  /// In en, this message translates to:
  /// **'Back'**
  String get wizardBack;

  /// No description provided for @wizardNext.
  ///
  /// In en, this message translates to:
  /// **'Next'**
  String get wizardNext;

  /// No description provided for @draftSaved.
  ///
  /// In en, this message translates to:
  /// **'Saved'**
  String get draftSaved;

  /// No description provided for @draftSaving.
  ///
  /// In en, this message translates to:
  /// **'Saving'**
  String get draftSaving;

  /// No description provided for @draftSaveFailed.
  ///
  /// In en, this message translates to:
  /// **'Not saved yet'**
  String get draftSaveFailed;

  /// No description provided for @draftConflictShort.
  ///
  /// In en, this message translates to:
  /// **'Changed elsewhere'**
  String get draftConflictShort;

  /// No description provided for @draftConflict.
  ///
  /// In en, this message translates to:
  /// **'This draft was changed on another device. Load the latest version to continue.'**
  String get draftConflict;

  /// No description provided for @draftReload.
  ///
  /// In en, this message translates to:
  /// **'Load latest'**
  String get draftReload;

  /// No description provided for @draftLimit.
  ///
  /// In en, this message translates to:
  /// **'You have reached the most drafts you can keep. Finish or delete one first.'**
  String get draftLimit;

  /// No description provided for @draftsTitle.
  ///
  /// In en, this message translates to:
  /// **'Your drafts'**
  String get draftsTitle;

  /// No description provided for @draftUntitled.
  ///
  /// In en, this message translates to:
  /// **'Untitled ad'**
  String get draftUntitled;

  /// No description provided for @draftSavedAt.
  ///
  /// In en, this message translates to:
  /// **'Saved {date}'**
  String draftSavedAt(String date);

  /// No description provided for @draftDeleteTitle.
  ///
  /// In en, this message translates to:
  /// **'Delete this draft?'**
  String get draftDeleteTitle;

  /// No description provided for @draftDeleteMessage.
  ///
  /// In en, this message translates to:
  /// **'Its answers are deleted. Photos not used elsewhere are removed later.'**
  String get draftDeleteMessage;

  /// No description provided for @draftDeleteButton.
  ///
  /// In en, this message translates to:
  /// **'Delete draft'**
  String get draftDeleteButton;

  /// No description provided for @postNewAd.
  ///
  /// In en, this message translates to:
  /// **'New ad'**
  String get postNewAd;

  /// No description provided for @postSignInMessage.
  ///
  /// In en, this message translates to:
  /// **'Sign in to post a room.'**
  String get postSignInMessage;

  /// No description provided for @postAdvertiserTitle.
  ///
  /// In en, this message translates to:
  /// **'Finish your advertiser profile'**
  String get postAdvertiserTitle;

  /// No description provided for @postAdvertiserMessage.
  ///
  /// In en, this message translates to:
  /// **'Choose who you are and accept the declarations before posting.'**
  String get postAdvertiserMessage;

  /// No description provided for @postAdvertiserButton.
  ///
  /// In en, this message translates to:
  /// **'Open advertiser profile'**
  String get postAdvertiserButton;

  /// No description provided for @postEmptyTitle.
  ///
  /// In en, this message translates to:
  /// **'No drafts yet'**
  String get postEmptyTitle;

  /// No description provided for @postEmptyMessage.
  ///
  /// In en, this message translates to:
  /// **'Start a new ad. Your answers are saved as you go, so you can finish later.'**
  String get postEmptyMessage;

  /// No description provided for @postalCodeLabel.
  ///
  /// In en, this message translates to:
  /// **'Postal code'**
  String get postalCodeLabel;

  /// No description provided for @postalCodeHint.
  ///
  /// In en, this message translates to:
  /// **'We use it to find the address and nearby MRT stations. It is never shown on the ad.'**
  String get postalCodeHint;

  /// No description provided for @postalLookUp.
  ///
  /// In en, this message translates to:
  /// **'Find'**
  String get postalLookUp;

  /// No description provided for @appVersionTitle.
  ///
  /// In en, this message translates to:
  /// **'App version'**
  String get appVersionTitle;

  /// No description provided for @updateReadyTitle.
  ///
  /// In en, this message translates to:
  /// **'A new version is ready'**
  String get updateReadyTitle;

  /// No description provided for @updateReadyMessage.
  ///
  /// In en, this message translates to:
  /// **'Update TohEain to get the latest improvements and fixes.'**
  String get updateReadyMessage;

  /// No description provided for @updateAction.
  ///
  /// In en, this message translates to:
  /// **'Update'**
  String get updateAction;

  /// No description provided for @updateNotNow.
  ///
  /// In en, this message translates to:
  /// **'Not now'**
  String get updateNotNow;

  /// No description provided for @updateNeededTitle.
  ///
  /// In en, this message translates to:
  /// **'Please update TohEain'**
  String get updateNeededTitle;

  /// No description provided for @updateNeededMessage.
  ///
  /// In en, this message translates to:
  /// **'This version can no longer be used. Update it in Google Play to continue. Your ads, messages and saved rooms are kept.'**
  String get updateNeededMessage;

  /// No description provided for @updateNeededMessageApple.
  ///
  /// In en, this message translates to:
  /// **'This version can no longer be used. Update it in the App Store to continue. Your ads, messages and saved rooms are kept.'**
  String get updateNeededMessageApple;

  /// No description provided for @updateStoreClosed.
  ///
  /// In en, this message translates to:
  /// **'Google Play did not open. Open it and look for TohEain.'**
  String get updateStoreClosed;

  /// No description provided for @updateStoreClosedApple.
  ///
  /// In en, this message translates to:
  /// **'The App Store did not open. Open it and look for TohEain.'**
  String get updateStoreClosedApple;

  /// No description provided for @dataSourcesTitle.
  ///
  /// In en, this message translates to:
  /// **'Station and address data'**
  String get dataSourcesTitle;

  /// No description provided for @dataSourcesNotice.
  ///
  /// In en, this message translates to:
  /// **'Contains information from Train Station Codes and Chinese Names, LTA MRT Station Exit and Master Plan 2025 Planning Area Boundary accessed on 26 December 2026 from LTA DataMall and data.gov.sg, and addresses from OneMap (Singapore Land Authority), which is made available under the terms of the Singapore Open Data Licence version 1.0.'**
  String get dataSourcesNotice;

  /// No description provided for @postalUnavailable.
  ///
  /// In en, this message translates to:
  /// **'The address search is not available right now. Try again in a few minutes.'**
  String get postalUnavailable;

  /// No description provided for @postalNotFound.
  ///
  /// In en, this message translates to:
  /// **'This postal code was not found. Check it and try again.'**
  String get postalNotFound;

  /// No description provided for @postalAddressPrivate.
  ///
  /// In en, this message translates to:
  /// **'The ad shows the street, the building name and the nearest station. For a landed house, a shophouse or \"Other property\" it shows only the town and the nearest station. It never shows the block, unit number or postal code.'**
  String get postalAddressPrivate;

  /// No description provided for @nearbyStationsTitle.
  ///
  /// In en, this message translates to:
  /// **'Nearby MRT stations'**
  String get nearbyStationsTitle;

  /// No description provided for @unitNumberLabel.
  ///
  /// In en, this message translates to:
  /// **'Unit number (private)'**
  String get unitNumberLabel;

  /// No description provided for @unitNumberHint.
  ///
  /// In en, this message translates to:
  /// **'Stored encrypted and never shown to anyone. Optional.'**
  String get unitNumberHint;

  /// No description provided for @unitNumberInvalid.
  ///
  /// In en, this message translates to:
  /// **'Write it like #05-123. It is saved once it has this form.'**
  String get unitNumberInvalid;

  /// No description provided for @propertyTypeLabel.
  ///
  /// In en, this message translates to:
  /// **'Type of home'**
  String get propertyTypeLabel;

  /// No description provided for @flatTypeLabel.
  ///
  /// In en, this message translates to:
  /// **'HDB flat type'**
  String get flatTypeLabel;

  /// No description provided for @ownerStayingLabel.
  ///
  /// In en, this message translates to:
  /// **'Does the owner live there?'**
  String get ownerStayingLabel;

  /// No description provided for @ownerStayingHdbHint.
  ///
  /// In en, this message translates to:
  /// **'If the owner does not live there, HDB must have approved renting out the whole flat.'**
  String get ownerStayingHdbHint;

  /// No description provided for @otherOccupantsLabel.
  ///
  /// In en, this message translates to:
  /// **'Other people living there'**
  String get otherOccupantsLabel;

  /// No description provided for @otherOccupantsHint.
  ///
  /// In en, this message translates to:
  /// **'Not counting the tenants of this ad. Leave empty if you prefer not to say.'**
  String get otherOccupantsHint;

  /// No description provided for @roomsIntro.
  ///
  /// In en, this message translates to:
  /// **'Add the rooms of the home that tenants should know about.'**
  String get roomsIntro;

  /// No description provided for @roomNumber.
  ///
  /// In en, this message translates to:
  /// **'Room {number}'**
  String roomNumber(int number);

  /// No description provided for @roomAdd.
  ///
  /// In en, this message translates to:
  /// **'Add room'**
  String get roomAdd;

  /// No description provided for @roomRemove.
  ///
  /// In en, this message translates to:
  /// **'Remove room'**
  String get roomRemove;

  /// No description provided for @roomTypeLabel.
  ///
  /// In en, this message translates to:
  /// **'Room type'**
  String get roomTypeLabel;

  /// No description provided for @bathroomLabel.
  ///
  /// In en, this message translates to:
  /// **'Bathroom'**
  String get bathroomLabel;

  /// No description provided for @bedLabel.
  ///
  /// In en, this message translates to:
  /// **'Bed'**
  String get bedLabel;

  /// No description provided for @furnishingLabel.
  ///
  /// In en, this message translates to:
  /// **'Furniture'**
  String get furnishingLabel;

  /// No description provided for @roomMaxOccupancyLabel.
  ///
  /// In en, this message translates to:
  /// **'Most people in this room'**
  String get roomMaxOccupancyLabel;

  /// No description provided for @arrangementLabel.
  ///
  /// In en, this message translates to:
  /// **'What are you renting out?'**
  String get arrangementLabel;

  /// No description provided for @offerRoomsLabel.
  ///
  /// In en, this message translates to:
  /// **'Which rooms?'**
  String get offerRoomsLabel;

  /// No description provided for @rentLabel.
  ///
  /// In en, this message translates to:
  /// **'Monthly rent'**
  String get rentLabel;

  /// No description provided for @priceBasisLabel.
  ///
  /// In en, this message translates to:
  /// **'The rent is'**
  String get priceBasisLabel;

  /// No description provided for @priceBasisHint.
  ///
  /// In en, this message translates to:
  /// **'Say what the rent covers, so tenants can compare fairly.'**
  String get priceBasisHint;

  /// No description provided for @depositLabel.
  ///
  /// In en, this message translates to:
  /// **'Deposit'**
  String get depositLabel;

  /// No description provided for @depositMonthsLabel.
  ///
  /// In en, this message translates to:
  /// **'Deposit in months of rent'**
  String get depositMonthsLabel;

  /// No description provided for @depositMonthsHint.
  ///
  /// In en, this message translates to:
  /// **'For example 1 or 1.5.'**
  String get depositMonthsHint;

  /// No description provided for @agentFeeLabel.
  ///
  /// In en, this message translates to:
  /// **'Agent fee'**
  String get agentFeeLabel;

  /// No description provided for @agentFeeAmountLabel.
  ///
  /// In en, this message translates to:
  /// **'Agent fee amount'**
  String get agentFeeAmountLabel;

  /// No description provided for @utilitiesLabel.
  ///
  /// In en, this message translates to:
  /// **'Utilities'**
  String get utilitiesLabel;

  /// No description provided for @utilitiesAmountLabel.
  ///
  /// In en, this message translates to:
  /// **'Utilities per month (about)'**
  String get utilitiesAmountLabel;

  /// No description provided for @valueRequired.
  ///
  /// In en, this message translates to:
  /// **'Required'**
  String get valueRequired;

  /// No description provided for @availableFromLabel.
  ///
  /// In en, this message translates to:
  /// **'Available from'**
  String get availableFromLabel;

  /// No description provided for @availableFromPick.
  ///
  /// In en, this message translates to:
  /// **'Choose a date'**
  String get availableFromPick;

  /// No description provided for @leaseLabel.
  ///
  /// In en, this message translates to:
  /// **'Lease length in months'**
  String get leaseLabel;

  /// No description provided for @leaseHint.
  ///
  /// In en, this message translates to:
  /// **'Leave empty if any length is fine.'**
  String get leaseHint;

  /// No description provided for @leaseMinLabel.
  ///
  /// In en, this message translates to:
  /// **'At least'**
  String get leaseMinLabel;

  /// No description provided for @leaseMaxLabel.
  ///
  /// In en, this message translates to:
  /// **'At most'**
  String get leaseMaxLabel;

  /// No description provided for @occupancyLabel.
  ///
  /// In en, this message translates to:
  /// **'People in this offer'**
  String get occupancyLabel;

  /// No description provided for @occupancyHint.
  ///
  /// In en, this message translates to:
  /// **'How many may stay, and how many already stay.'**
  String get occupancyHint;

  /// No description provided for @occupancyMaxLabel.
  ///
  /// In en, this message translates to:
  /// **'Most'**
  String get occupancyMaxLabel;

  /// No description provided for @occupancyCurrentLabel.
  ///
  /// In en, this message translates to:
  /// **'Already living'**
  String get occupancyCurrentLabel;

  /// No description provided for @forGenderLabel.
  ///
  /// In en, this message translates to:
  /// **'For gender'**
  String get forGenderLabel;

  /// No description provided for @genderMale.
  ///
  /// In en, this message translates to:
  /// **'Male'**
  String get genderMale;

  /// No description provided for @genderFemale.
  ///
  /// In en, this message translates to:
  /// **'Female'**
  String get genderFemale;

  /// No description provided for @genderBoth.
  ///
  /// In en, this message translates to:
  /// **'Both'**
  String get genderBoth;

  /// No description provided for @genderMaleOnly.
  ///
  /// In en, this message translates to:
  /// **'Male only'**
  String get genderMaleOnly;

  /// No description provided for @genderFemaleOnly.
  ///
  /// In en, this message translates to:
  /// **'Female only'**
  String get genderFemaleOnly;

  /// No description provided for @filterForGenderHint.
  ///
  /// In en, this message translates to:
  /// **'Rooms for both are shown too.'**
  String get filterForGenderHint;

  /// No description provided for @couplesLabel.
  ///
  /// In en, this message translates to:
  /// **'Couples'**
  String get couplesLabel;

  /// No description provided for @couplesWelcome.
  ///
  /// In en, this message translates to:
  /// **'Welcome'**
  String get couplesWelcome;

  /// No description provided for @couplesNot.
  ///
  /// In en, this message translates to:
  /// **'Not possible'**
  String get couplesNot;

  /// No description provided for @filterCouples.
  ///
  /// In en, this message translates to:
  /// **'Couples welcome'**
  String get filterCouples;

  /// No description provided for @airconLabel.
  ///
  /// In en, this message translates to:
  /// **'Air-con use'**
  String get airconLabel;

  /// No description provided for @airconHint.
  ///
  /// In en, this message translates to:
  /// **'Leave empty if the room has no air-con.'**
  String get airconHint;

  /// No description provided for @airconAnyTime.
  ///
  /// In en, this message translates to:
  /// **'Any time'**
  String get airconAnyTime;

  /// No description provided for @airconLimitedHours.
  ///
  /// In en, this message translates to:
  /// **'Certain hours only'**
  String get airconLimitedHours;

  /// No description provided for @floorLabel.
  ///
  /// In en, this message translates to:
  /// **'Floor'**
  String get floorLabel;

  /// No description provided for @floorHint.
  ///
  /// In en, this message translates to:
  /// **'About how high the home is. The exact floor is not shown.'**
  String get floorHint;

  /// No description provided for @floorLow.
  ///
  /// In en, this message translates to:
  /// **'Low'**
  String get floorLow;

  /// No description provided for @floorMiddle.
  ///
  /// In en, this message translates to:
  /// **'Middle'**
  String get floorMiddle;

  /// No description provided for @floorHigh.
  ///
  /// In en, this message translates to:
  /// **'High'**
  String get floorHigh;

  /// No description provided for @cookingLabel.
  ///
  /// In en, this message translates to:
  /// **'Cooking'**
  String get cookingLabel;

  /// No description provided for @smokingLabel.
  ///
  /// In en, this message translates to:
  /// **'Smoking'**
  String get smokingLabel;

  /// No description provided for @visitorsLabel.
  ///
  /// In en, this message translates to:
  /// **'Visitors'**
  String get visitorsLabel;

  /// No description provided for @petsLabel.
  ///
  /// In en, this message translates to:
  /// **'Pets'**
  String get petsLabel;

  /// No description provided for @photosIntro.
  ///
  /// In en, this message translates to:
  /// **'Add clear photos of the room and shared areas. The first photo is the cover.'**
  String get photosIntro;

  /// No description provided for @photosPrivacy.
  ///
  /// In en, this message translates to:
  /// **'Photos are made smaller, and location and camera details are removed before they are stored.'**
  String get photosPrivacy;

  /// No description provided for @photosAdd.
  ///
  /// In en, this message translates to:
  /// **'Add photos'**
  String get photosAdd;

  /// No description provided for @photosCount.
  ///
  /// In en, this message translates to:
  /// **'{count} of {max} photos'**
  String photosCount(int count, int max);

  /// No description provided for @photosFailed.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =1{1 photo} other{{count} photos}} could not be added.'**
  String photosFailed(int count);

  /// No description provided for @photosUploading.
  ///
  /// In en, this message translates to:
  /// **'{done} of {total} photos uploaded'**
  String photosUploading(int done, int total);

  /// No description provided for @photosNotUploaded.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =1{1 photo was not uploaded.} other{{count} photos were not uploaded.}}'**
  String photosNotUploaded(int count);

  /// No description provided for @photosLeaveOut.
  ///
  /// In en, this message translates to:
  /// **'Leave out'**
  String get photosLeaveOut;

  /// No description provided for @photoCover.
  ///
  /// In en, this message translates to:
  /// **'Cover photo'**
  String get photoCover;

  /// No description provided for @photoNumber.
  ///
  /// In en, this message translates to:
  /// **'Photo {number}'**
  String photoNumber(int number);

  /// No description provided for @photoEnlarge.
  ///
  /// In en, this message translates to:
  /// **'Show photo {number} large'**
  String photoEnlarge(int number);

  /// No description provided for @photoMakeCover.
  ///
  /// In en, this message translates to:
  /// **'Make cover photo'**
  String get photoMakeCover;

  /// No description provided for @photoRemove.
  ///
  /// In en, this message translates to:
  /// **'Remove photo'**
  String get photoRemove;

  /// No description provided for @photoLimit.
  ///
  /// In en, this message translates to:
  /// **'You have uploaded the most photos allowed. Remove some you do not use.'**
  String get photoLimit;

  /// No description provided for @photoTooLarge.
  ///
  /// In en, this message translates to:
  /// **'This photo is too large.'**
  String get photoTooLarge;

  /// No description provided for @photoTooSmall.
  ///
  /// In en, this message translates to:
  /// **'This photo is too small. Use a sharper photo.'**
  String get photoTooSmall;

  /// No description provided for @photoUnsupported.
  ///
  /// In en, this message translates to:
  /// **'This file is not a photo the app can use. Use JPEG, PNG or WebP.'**
  String get photoUnsupported;

  /// No description provided for @photoStorageUnavailable.
  ///
  /// In en, this message translates to:
  /// **'Photos cannot be saved right now. Try again later.'**
  String get photoStorageUnavailable;

  /// No description provided for @textIntro.
  ///
  /// In en, this message translates to:
  /// **'Write a title in Myanmar, English or both. The app can write a first version from your answers.'**
  String get textIntro;

  /// No description provided for @textNoContactHint.
  ///
  /// In en, this message translates to:
  /// **'Do not put names of people, phone numbers, links or the unit number in the text: ads that have them are checked by a moderator first.'**
  String get textNoContactHint;

  /// No description provided for @templateWrite.
  ///
  /// In en, this message translates to:
  /// **'Write it for me'**
  String get templateWrite;

  /// No description provided for @templateReplaceTitle.
  ///
  /// In en, this message translates to:
  /// **'Replace your text?'**
  String get templateReplaceTitle;

  /// No description provided for @templateReplaceMessage.
  ///
  /// In en, this message translates to:
  /// **'The titles and descriptions in both languages are written again from your answers.'**
  String get templateReplaceMessage;

  /// No description provided for @templateReplaceButton.
  ///
  /// In en, this message translates to:
  /// **'Replace'**
  String get templateReplaceButton;

  /// No description provided for @aiTitle.
  ///
  /// In en, this message translates to:
  /// **'AI help'**
  String get aiTitle;

  /// No description provided for @aiNotice.
  ///
  /// In en, this message translates to:
  /// **'When you tap a button, your answers about the room and your own text are sent to the AI company Anthropic in the USA. Your name, phone number and address are not sent.'**
  String get aiNotice;

  /// No description provided for @aiWrite.
  ///
  /// In en, this message translates to:
  /// **'Write with AI'**
  String get aiWrite;

  /// No description provided for @aiToMyanmar.
  ///
  /// In en, this message translates to:
  /// **'Translate to Myanmar'**
  String get aiToMyanmar;

  /// No description provided for @aiToEnglish.
  ///
  /// In en, this message translates to:
  /// **'Translate to English'**
  String get aiToEnglish;

  /// No description provided for @aiImprove.
  ///
  /// In en, this message translates to:
  /// **'Make easier to read'**
  String get aiImprove;

  /// No description provided for @aiWorking.
  ///
  /// In en, this message translates to:
  /// **'AI is writing. This can take a minute.'**
  String get aiWorking;

  /// No description provided for @aiCheck.
  ///
  /// In en, this message translates to:
  /// **'Check that everything is right. If you use this text, it replaces yours below.'**
  String get aiCheck;

  /// No description provided for @aiUse.
  ///
  /// In en, this message translates to:
  /// **'Use this text'**
  String get aiUse;

  /// No description provided for @aiKeep.
  ///
  /// In en, this message translates to:
  /// **'Keep mine'**
  String get aiKeep;

  /// No description provided for @aiErrorDailyLimit.
  ///
  /// In en, this message translates to:
  /// **'You have used all AI requests for today. You can use \"Write it for me\" at any time.'**
  String get aiErrorDailyLimit;

  /// No description provided for @aiErrorUnavailable.
  ///
  /// In en, this message translates to:
  /// **'AI help is not available right now. You can use \"Write it for me\" at any time.'**
  String get aiErrorUnavailable;

  /// No description provided for @aiErrorNotEnoughAnswers.
  ///
  /// In en, this message translates to:
  /// **'Answer a few more questions about the room first.'**
  String get aiErrorNotEnoughAnswers;

  /// No description provided for @aiErrorPersonalDetails.
  ///
  /// In en, this message translates to:
  /// **'Your text seems to have a phone number, link, name or address in it. Remove it first, so it is not sent.'**
  String get aiErrorPersonalDetails;

  /// No description provided for @aiErrorNoText.
  ///
  /// In en, this message translates to:
  /// **'AI could not write a good text this time. Try again, or use \"Write it for me\".'**
  String get aiErrorNoText;

  /// No description provided for @missingTitle.
  ///
  /// In en, this message translates to:
  /// **'Not answered yet'**
  String get missingTitle;

  /// No description provided for @missingMessage.
  ///
  /// In en, this message translates to:
  /// **'Tenants often ask about these. You can answer them or leave them out.'**
  String get missingMessage;

  /// No description provided for @aiRemaining.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =0{No AI requests left today} one{1 AI request left today} other{{count} AI requests left today}}'**
  String aiRemaining(int count);

  /// No description provided for @titleMyLabel.
  ///
  /// In en, this message translates to:
  /// **'Title in Myanmar'**
  String get titleMyLabel;

  /// No description provided for @titleEnLabel.
  ///
  /// In en, this message translates to:
  /// **'Title in English'**
  String get titleEnLabel;

  /// No description provided for @descriptionMyLabel.
  ///
  /// In en, this message translates to:
  /// **'Description in Myanmar'**
  String get descriptionMyLabel;

  /// No description provided for @descriptionEnLabel.
  ///
  /// In en, this message translates to:
  /// **'Description in English'**
  String get descriptionEnLabel;

  /// No description provided for @templateTitle.
  ///
  /// In en, this message translates to:
  /// **'{what} in {home}'**
  String templateTitle(String what, String home);

  /// No description provided for @templateTitleNear.
  ///
  /// In en, this message translates to:
  /// **'{what} in {home} near {station}'**
  String templateTitleNear(String what, String home, String station);

  /// No description provided for @templateTitleForMale.
  ///
  /// In en, this message translates to:
  /// **'Looking for a male roommate in {room}'**
  String templateTitleForMale(String room);

  /// No description provided for @templateTitleForFemale.
  ///
  /// In en, this message translates to:
  /// **'Looking for a female roommate in {room}'**
  String templateTitleForFemale(String room);

  /// No description provided for @templateTitleStation.
  ///
  /// In en, this message translates to:
  /// **'{what} near {station}'**
  String templateTitleStation(String what, String station);

  /// No description provided for @templateRoom.
  ///
  /// In en, this message translates to:
  /// **'Room: {value}'**
  String templateRoom(String value);

  /// No description provided for @templateBathroom.
  ///
  /// In en, this message translates to:
  /// **'Bathroom: {value}'**
  String templateBathroom(String value);

  /// No description provided for @templateFurnishing.
  ///
  /// In en, this message translates to:
  /// **'Furniture: {value}'**
  String templateFurnishing(String value);

  /// No description provided for @templateRent.
  ///
  /// In en, this message translates to:
  /// **'Rent: {value}'**
  String templateRent(String value);

  /// No description provided for @templateDeposit.
  ///
  /// In en, this message translates to:
  /// **'Deposit: {value}'**
  String templateDeposit(String value);

  /// No description provided for @templateUtilities.
  ///
  /// In en, this message translates to:
  /// **'Utilities: {value}'**
  String templateUtilities(String value);

  /// No description provided for @templateAvailable.
  ///
  /// In en, this message translates to:
  /// **'Available from {value}'**
  String templateAvailable(String value);

  /// No description provided for @templateLease.
  ///
  /// In en, this message translates to:
  /// **'Lease: {value}'**
  String templateLease(String value);

  /// No description provided for @templateForGender.
  ///
  /// In en, this message translates to:
  /// **'For gender: {value}'**
  String templateForGender(String value);

  /// No description provided for @templateCooking.
  ///
  /// In en, this message translates to:
  /// **'Cooking: {value}'**
  String templateCooking(String value);

  /// No description provided for @templateSmoking.
  ///
  /// In en, this message translates to:
  /// **'Smoking: {value}'**
  String templateSmoking(String value);

  /// No description provided for @templateVisitors.
  ///
  /// In en, this message translates to:
  /// **'Visitors: {value}'**
  String templateVisitors(String value);

  /// No description provided for @templatePets.
  ///
  /// In en, this message translates to:
  /// **'Pets: {value}'**
  String templatePets(String value);

  /// No description provided for @templateCouples.
  ///
  /// In en, this message translates to:
  /// **'Couples are welcome.'**
  String get templateCouples;

  /// No description provided for @templateAircon.
  ///
  /// In en, this message translates to:
  /// **'Air-con: {value}'**
  String templateAircon(String value);

  /// No description provided for @templateFloor.
  ///
  /// In en, this message translates to:
  /// **'Floor: {value}'**
  String templateFloor(String value);

  /// No description provided for @templateOwnerStaying.
  ///
  /// In en, this message translates to:
  /// **'The owner lives in the home.'**
  String get templateOwnerStaying;

  /// No description provided for @templateStation.
  ///
  /// In en, this message translates to:
  /// **'Near {value} MRT station.'**
  String templateStation(String value);

  /// No description provided for @contactChannelsLabel.
  ///
  /// In en, this message translates to:
  /// **'How can tenants contact you?'**
  String get contactChannelsLabel;

  /// No description provided for @contactChannelsHint.
  ///
  /// In en, this message translates to:
  /// **'Tenants can always write to you in the app. You can offer other contacts too. They come from your advertiser profile, and tenants see one only after you confirmed it with a code.'**
  String get contactChannelsHint;

  /// No description provided for @contactChatAlways.
  ///
  /// In en, this message translates to:
  /// **'Chat in the app: always on'**
  String get contactChatAlways;

  /// No description provided for @contactInAppChat.
  ///
  /// In en, this message translates to:
  /// **'Chat in the app'**
  String get contactInAppChat;

  /// No description provided for @previewProblemsTitle.
  ///
  /// In en, this message translates to:
  /// **'Still needed before publishing'**
  String get previewProblemsTitle;

  /// No description provided for @previewReady.
  ///
  /// In en, this message translates to:
  /// **'Ready to publish. It goes live at once.'**
  String get previewReady;

  /// No description provided for @previewWillBeReviewed.
  ///
  /// In en, this message translates to:
  /// **'A moderator checks this ad before it is shown.'**
  String get previewWillBeReviewed;

  /// No description provided for @previewDeclarationsTitle.
  ///
  /// In en, this message translates to:
  /// **'Your declarations'**
  String get previewDeclarationsTitle;

  /// No description provided for @previewDeclarationsAccepted.
  ///
  /// In en, this message translates to:
  /// **'By publishing, you confirm the declarations you accepted are true for this ad.'**
  String get previewDeclarationsAccepted;

  /// No description provided for @requiredMark.
  ///
  /// In en, this message translates to:
  /// **'Required'**
  String get requiredMark;

  /// No description provided for @requiredIntro.
  ///
  /// In en, this message translates to:
  /// **'Questions marked Required must be answered before publishing. The others are optional.'**
  String get requiredIntro;

  /// No description provided for @requiredOpen.
  ///
  /// In en, this message translates to:
  /// **'Please answer this.'**
  String get requiredOpen;

  /// No description provided for @requiredBasis.
  ///
  /// In en, this message translates to:
  /// **'What the rent covers'**
  String get requiredBasis;

  /// No description provided for @requiredRoom.
  ///
  /// In en, this message translates to:
  /// **'At least one room is required'**
  String get requiredRoom;

  /// No description provided for @requiredTitle.
  ///
  /// In en, this message translates to:
  /// **'A title in one language is required'**
  String get requiredTitle;

  /// No description provided for @answerNotAccepted.
  ///
  /// In en, this message translates to:
  /// **'Please check this answer.'**
  String get answerNotAccepted;

  /// No description provided for @wizardBackToCheck.
  ///
  /// In en, this message translates to:
  /// **'Check again'**
  String get wizardBackToCheck;

  /// No description provided for @previewProblemsHint.
  ///
  /// In en, this message translates to:
  /// **'Tap a line to go to the question.'**
  String get previewProblemsHint;

  /// No description provided for @problemAnswerRefused.
  ///
  /// In en, this message translates to:
  /// **'This answer could not be saved. Please change it.'**
  String get problemAnswerRefused;

  /// No description provided for @problemPriceBasis.
  ///
  /// In en, this message translates to:
  /// **'A rent per bed is only for a bed space, and a rent for the whole unit only for the whole home.'**
  String get problemPriceBasis;

  /// No description provided for @problemDeposit.
  ///
  /// In en, this message translates to:
  /// **'Say how many months of rent the deposit is, from 0.5 to 24.'**
  String get problemDeposit;

  /// No description provided for @problemAgentFee.
  ///
  /// In en, this message translates to:
  /// **'Write the amount of the agent fee.'**
  String get problemAgentFee;

  /// No description provided for @problemMinLease.
  ///
  /// In en, this message translates to:
  /// **'An HDB flat needs a minimum lease, and this one is missing or too short.'**
  String get problemMinLease;

  /// No description provided for @leaseHdbHint.
  ///
  /// In en, this message translates to:
  /// **'An HDB flat needs a minimum lease. \"At most\" may stay empty.'**
  String get leaseHdbHint;

  /// No description provided for @numberAboveZero.
  ///
  /// In en, this message translates to:
  /// **'Write an amount above 0.'**
  String get numberAboveZero;

  /// No description provided for @numberRange.
  ///
  /// In en, this message translates to:
  /// **'Write a number from {min} to {max}.'**
  String numberRange(String min, String max);

  /// No description provided for @numberHalfSteps.
  ///
  /// In en, this message translates to:
  /// **'Write a number from {min} to {max}, in steps of 0.5. This is months of rent, not dollars.'**
  String numberHalfSteps(String min, String max);

  /// No description provided for @problemFieldRequired.
  ///
  /// In en, this message translates to:
  /// **'Answer the missing question in: {step}'**
  String problemFieldRequired(String step);

  /// No description provided for @problemTooManyPhotos.
  ///
  /// In en, this message translates to:
  /// **'The ad has too many photos. Remove some under Photos.'**
  String get problemTooManyPhotos;

  /// No description provided for @problemPhotoMissing.
  ///
  /// In en, this message translates to:
  /// **'A photo is no longer available. Remove it and add it again.'**
  String get problemPhotoMissing;

  /// No description provided for @problemAdvertiserNotReady.
  ///
  /// In en, this message translates to:
  /// **'Finish your advertiser profile and accept the current declarations first.'**
  String get problemAdvertiserNotReady;

  /// No description provided for @problemOwnerStayingRequired.
  ///
  /// In en, this message translates to:
  /// **'Say whether the owner lives in the flat.'**
  String get problemOwnerStayingRequired;

  /// No description provided for @publishBlocked.
  ///
  /// In en, this message translates to:
  /// **'Something still stops publishing. Check the list and try again.'**
  String get publishBlocked;

  /// No description provided for @publishButton.
  ///
  /// In en, this message translates to:
  /// **'Publish'**
  String get publishButton;

  /// No description provided for @publishForReview.
  ///
  /// In en, this message translates to:
  /// **'Send for review'**
  String get publishForReview;

  /// No description provided for @publishedLiveTitle.
  ///
  /// In en, this message translates to:
  /// **'Your ad is live'**
  String get publishedLiveTitle;

  /// No description provided for @publishedLiveMessage.
  ///
  /// In en, this message translates to:
  /// **'Tenants can find it in search now.'**
  String get publishedLiveMessage;

  /// No description provided for @publishedReviewTitle.
  ///
  /// In en, this message translates to:
  /// **'Waiting for review'**
  String get publishedReviewTitle;

  /// No description provided for @publishedReviewMessage.
  ///
  /// In en, this message translates to:
  /// **'A moderator checks your ad before it is shown. Reasons:'**
  String get publishedReviewMessage;

  /// No description provided for @publishedViewListing.
  ///
  /// In en, this message translates to:
  /// **'View ad'**
  String get publishedViewListing;

  /// No description provided for @publishedBackToAds.
  ///
  /// In en, this message translates to:
  /// **'Back to my ads'**
  String get publishedBackToAds;

  /// No description provided for @reviewContactInText.
  ///
  /// In en, this message translates to:
  /// **'The text has contact details.'**
  String get reviewContactInText;

  /// No description provided for @reviewLinkInText.
  ///
  /// In en, this message translates to:
  /// **'The text has a link.'**
  String get reviewLinkInText;

  /// No description provided for @reviewUnitInText.
  ///
  /// In en, this message translates to:
  /// **'The text has a unit number.'**
  String get reviewUnitInText;

  /// No description provided for @reviewOffensiveWord.
  ///
  /// In en, this message translates to:
  /// **'The text has a word that may offend people.'**
  String get reviewOffensiveWord;

  /// No description provided for @reviewNameInText.
  ///
  /// In en, this message translates to:
  /// **'The text may have a person\'s name.'**
  String get reviewNameInText;

  /// No description provided for @reviewDuplicate.
  ///
  /// In en, this message translates to:
  /// **'It looks like another ad.'**
  String get reviewDuplicate;

  /// No description provided for @reviewFirstListing.
  ///
  /// In en, this message translates to:
  /// **'It is your first ad.'**
  String get reviewFirstListing;

  /// No description provided for @reviewAll.
  ///
  /// In en, this message translates to:
  /// **'All new ads are checked at the moment.'**
  String get reviewAll;

  /// No description provided for @tooManyRequests.
  ///
  /// In en, this message translates to:
  /// **'Too many tries. Wait a moment and try again.'**
  String get tooManyRequests;

  /// No description provided for @myAdsTitle.
  ///
  /// In en, this message translates to:
  /// **'My ads'**
  String get myAdsTitle;

  /// No description provided for @myAdsEmptyTitle.
  ///
  /// In en, this message translates to:
  /// **'No ads yet'**
  String get myAdsEmptyTitle;

  /// No description provided for @myAdsEmptyMessage.
  ///
  /// In en, this message translates to:
  /// **'Ads you publish appear here, with their views and what you can do next.'**
  String get myAdsEmptyMessage;

  /// No description provided for @adStateActive.
  ///
  /// In en, this message translates to:
  /// **'Live'**
  String get adStateActive;

  /// No description provided for @adStatePendingReview.
  ///
  /// In en, this message translates to:
  /// **'Waiting for review'**
  String get adStatePendingReview;

  /// No description provided for @adStatePaused.
  ///
  /// In en, this message translates to:
  /// **'Paused'**
  String get adStatePaused;

  /// No description provided for @adStateRented.
  ///
  /// In en, this message translates to:
  /// **'Rented'**
  String get adStateRented;

  /// No description provided for @adStateExpired.
  ///
  /// In en, this message translates to:
  /// **'Expired'**
  String get adStateExpired;

  /// No description provided for @adStateArchived.
  ///
  /// In en, this message translates to:
  /// **'Archived'**
  String get adStateArchived;

  /// No description provided for @adStateRejected.
  ///
  /// In en, this message translates to:
  /// **'Not approved'**
  String get adStateRejected;

  /// No description provided for @adStateRemoved.
  ///
  /// In en, this message translates to:
  /// **'Removed'**
  String get adStateRemoved;

  /// No description provided for @adExpiresOn.
  ///
  /// In en, this message translates to:
  /// **'Visible until {date}'**
  String adExpiresOn(String date);

  /// No description provided for @adExpiresSoon.
  ///
  /// In en, this message translates to:
  /// **'Expires on {date}. Repost to keep it visible.'**
  String adExpiresSoon(String date);

  /// No description provided for @adExpiredMessage.
  ///
  /// In en, this message translates to:
  /// **'This ad has expired. Repost it to show it again.'**
  String get adExpiredMessage;

  /// No description provided for @adViews.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =0{No views in 30 days} =1{1 view in 30 days} other{{count} views in 30 days}}'**
  String adViews(int count);

  /// No description provided for @adRepostAvailableOn.
  ///
  /// In en, this message translates to:
  /// **'You can repost from {date}.'**
  String adRepostAvailableOn(String date);

  /// No description provided for @adReviewReasonsTitle.
  ///
  /// In en, this message translates to:
  /// **'Why it waits for review'**
  String get adReviewReasonsTitle;

  /// No description provided for @adRejectedMessage.
  ///
  /// In en, this message translates to:
  /// **'A moderator did not approve this ad. Change it, then send it for review again.'**
  String get adRejectedMessage;

  /// No description provided for @adPendingMessage.
  ///
  /// In en, this message translates to:
  /// **'A moderator checks this ad before it shows in search.'**
  String get adPendingMessage;

  /// No description provided for @adAskTitle.
  ///
  /// In en, this message translates to:
  /// **'Is the room still available?'**
  String get adAskTitle;

  /// No description provided for @adAskMessage.
  ///
  /// In en, this message translates to:
  /// **'Please answer by {date}. Without an answer the ad will be paused.'**
  String adAskMessage(String date);

  /// No description provided for @adPausedWithoutAnswerMessage.
  ///
  /// In en, this message translates to:
  /// **'Your ad is paused because you did not answer. If the room is still available, one tap shows it again.'**
  String get adPausedWithoutAnswerMessage;

  /// No description provided for @adAnswerRented.
  ///
  /// In en, this message translates to:
  /// **'Rented'**
  String get adAnswerRented;

  /// No description provided for @adPausedMessage.
  ///
  /// In en, this message translates to:
  /// **'Paused ads are hidden from search until you show them again.'**
  String get adPausedMessage;

  /// No description provided for @adActionRepost.
  ///
  /// In en, this message translates to:
  /// **'Repost'**
  String get adActionRepost;

  /// No description provided for @adActionEdit.
  ///
  /// In en, this message translates to:
  /// **'Edit'**
  String get adActionEdit;

  /// No description provided for @adActionPause.
  ///
  /// In en, this message translates to:
  /// **'Pause'**
  String get adActionPause;

  /// No description provided for @adActionResume.
  ///
  /// In en, this message translates to:
  /// **'Show again'**
  String get adActionResume;

  /// No description provided for @adActionMarkRented.
  ///
  /// In en, this message translates to:
  /// **'Mark as rented'**
  String get adActionMarkRented;

  /// No description provided for @adActionConfirmAvailability.
  ///
  /// In en, this message translates to:
  /// **'Still available'**
  String get adActionConfirmAvailability;

  /// No description provided for @adActionArchive.
  ///
  /// In en, this message translates to:
  /// **'Archive'**
  String get adActionArchive;

  /// No description provided for @adActionDelete.
  ///
  /// In en, this message translates to:
  /// **'Delete'**
  String get adActionDelete;

  /// No description provided for @adActionResubmit.
  ///
  /// In en, this message translates to:
  /// **'Send for review again'**
  String get adActionResubmit;

  /// No description provided for @adActionShare.
  ///
  /// In en, this message translates to:
  /// **'Share'**
  String get adActionShare;

  /// No description provided for @adActionView.
  ///
  /// In en, this message translates to:
  /// **'View ad'**
  String get adActionView;

  /// No description provided for @adDeleteTitle.
  ///
  /// In en, this message translates to:
  /// **'Delete this ad?'**
  String get adDeleteTitle;

  /// No description provided for @adDeleteMessage.
  ///
  /// In en, this message translates to:
  /// **'It disappears from My ads. You cannot undo this.'**
  String get adDeleteMessage;

  /// No description provided for @adMarkRentedTitle.
  ///
  /// In en, this message translates to:
  /// **'Mark as rented?'**
  String get adMarkRentedTitle;

  /// No description provided for @adMarkRentedMessage.
  ///
  /// In en, this message translates to:
  /// **'The ad is hidden from search. You can repost it later.'**
  String get adMarkRentedMessage;

  /// No description provided for @adConfirmed.
  ///
  /// In en, this message translates to:
  /// **'Thanks, tenants see that it is still available.'**
  String get adConfirmed;

  /// No description provided for @adDone.
  ///
  /// In en, this message translates to:
  /// **'Done.'**
  String get adDone;

  /// No description provided for @repostTitle.
  ///
  /// In en, this message translates to:
  /// **'Repost ad'**
  String get repostTitle;

  /// No description provided for @repostMessage.
  ///
  /// In en, this message translates to:
  /// **'Check the rent and the move-in date. The ad then shows again as new.'**
  String get repostMessage;

  /// No description provided for @repostConfirm.
  ///
  /// In en, this message translates to:
  /// **'Repost now'**
  String get repostConfirm;

  /// No description provided for @repostDone.
  ///
  /// In en, this message translates to:
  /// **'Your ad is live again.'**
  String get repostDone;

  /// No description provided for @repostPriceInvalid.
  ///
  /// In en, this message translates to:
  /// **'Enter the monthly rent.'**
  String get repostPriceInvalid;

  /// No description provided for @statsTitle.
  ///
  /// In en, this message translates to:
  /// **'Views'**
  String get statsTitle;

  /// No description provided for @statsViews.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =1{1 view} other{{count} views}}'**
  String statsViews(int count);

  /// No description provided for @statsShares.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =1{1 share} other{{count} shares}}'**
  String statsShares(int count);

  /// No description provided for @statsLast30Days.
  ///
  /// In en, this message translates to:
  /// **'Last 30 days'**
  String get statsLast30Days;

  /// No description provided for @statsNote.
  ///
  /// In en, this message translates to:
  /// **'Your own views are not counted.'**
  String get statsNote;

  /// No description provided for @historyTitle.
  ///
  /// In en, this message translates to:
  /// **'History'**
  String get historyTitle;

  /// No description provided for @historySubmitted.
  ///
  /// In en, this message translates to:
  /// **'Published'**
  String get historySubmitted;

  /// No description provided for @historyApproved.
  ///
  /// In en, this message translates to:
  /// **'Approved'**
  String get historyApproved;

  /// No description provided for @historyRejected.
  ///
  /// In en, this message translates to:
  /// **'Not approved'**
  String get historyRejected;

  /// No description provided for @historyEdited.
  ///
  /// In en, this message translates to:
  /// **'Edited'**
  String get historyEdited;

  /// No description provided for @historyHeldForReview.
  ///
  /// In en, this message translates to:
  /// **'Sent for review'**
  String get historyHeldForReview;

  /// No description provided for @historyResubmitted.
  ///
  /// In en, this message translates to:
  /// **'Sent for review again'**
  String get historyResubmitted;

  /// No description provided for @historyPaused.
  ///
  /// In en, this message translates to:
  /// **'Paused'**
  String get historyPaused;

  /// No description provided for @historyPausedWithoutAnswer.
  ///
  /// In en, this message translates to:
  /// **'Paused, no answer whether the room is still available'**
  String get historyPausedWithoutAnswer;

  /// No description provided for @historyResumed.
  ///
  /// In en, this message translates to:
  /// **'Shown again'**
  String get historyResumed;

  /// No description provided for @historyMarkedRented.
  ///
  /// In en, this message translates to:
  /// **'Marked as rented'**
  String get historyMarkedRented;

  /// No description provided for @historyExpired.
  ///
  /// In en, this message translates to:
  /// **'Expired'**
  String get historyExpired;

  /// No description provided for @historyReposted.
  ///
  /// In en, this message translates to:
  /// **'Reposted'**
  String get historyReposted;

  /// No description provided for @historyAvailabilityConfirmed.
  ///
  /// In en, this message translates to:
  /// **'Confirmed still available'**
  String get historyAvailabilityConfirmed;

  /// No description provided for @historyArchived.
  ///
  /// In en, this message translates to:
  /// **'Archived'**
  String get historyArchived;

  /// No description provided for @historyRemoved.
  ///
  /// In en, this message translates to:
  /// **'Removed by a moderator'**
  String get historyRemoved;

  /// No description provided for @historyDeleted.
  ///
  /// In en, this message translates to:
  /// **'Deleted'**
  String get historyDeleted;

  /// No description provided for @historyChangeText.
  ///
  /// In en, this message translates to:
  /// **'text'**
  String get historyChangeText;

  /// No description provided for @historyChangePhotos.
  ///
  /// In en, this message translates to:
  /// **'photos'**
  String get historyChangePhotos;

  /// No description provided for @historyChangeContact.
  ///
  /// In en, this message translates to:
  /// **'contact'**
  String get historyChangeContact;

  /// No description provided for @historyChangePrice.
  ///
  /// In en, this message translates to:
  /// **'price'**
  String get historyChangePrice;

  /// No description provided for @historyChangeAvailability.
  ///
  /// In en, this message translates to:
  /// **'move-in'**
  String get historyChangeAvailability;

  /// No description provided for @historyChangeDetails.
  ///
  /// In en, this message translates to:
  /// **'details'**
  String get historyChangeDetails;

  /// No description provided for @editTitle.
  ///
  /// In en, this message translates to:
  /// **'Edit ad'**
  String get editTitle;

  /// No description provided for @editSave.
  ///
  /// In en, this message translates to:
  /// **'Save changes'**
  String get editSave;

  /// No description provided for @editSaved.
  ///
  /// In en, this message translates to:
  /// **'Changes saved.'**
  String get editSaved;

  /// No description provided for @editLockedTitle.
  ///
  /// In en, this message translates to:
  /// **'Fixed after publishing'**
  String get editLockedTitle;

  /// No description provided for @editLockedMessage.
  ///
  /// In en, this message translates to:
  /// **'The address, the property and the rooms cannot change. Post a new ad for another room.'**
  String get editLockedMessage;

  /// No description provided for @editHeldTitle.
  ///
  /// In en, this message translates to:
  /// **'Waiting for review'**
  String get editHeldTitle;

  /// No description provided for @editHeldMessage.
  ///
  /// In en, this message translates to:
  /// **'A moderator checks your changes before the ad shows again.'**
  String get editHeldMessage;

  /// No description provided for @editDiscardTitle.
  ///
  /// In en, this message translates to:
  /// **'Discard your changes?'**
  String get editDiscardTitle;

  /// No description provided for @editDiscardMessage.
  ///
  /// In en, this message translates to:
  /// **'They are not saved.'**
  String get editDiscardMessage;

  /// No description provided for @editDiscard.
  ///
  /// In en, this message translates to:
  /// **'Discard'**
  String get editDiscard;

  /// No description provided for @editConflict.
  ///
  /// In en, this message translates to:
  /// **'This ad was changed on another device. Load the latest version to continue.'**
  String get editConflict;

  /// No description provided for @adInvalidState.
  ///
  /// In en, this message translates to:
  /// **'This is not possible for the ad right now. Pull down to refresh.'**
  String get adInvalidState;

  /// No description provided for @adRepostTooSoon.
  ///
  /// In en, this message translates to:
  /// **'This ad was posted recently. Try again later.'**
  String get adRepostTooSoon;

  /// No description provided for @adOfferAlreadyLive.
  ///
  /// In en, this message translates to:
  /// **'Another live ad already offers this room.'**
  String get adOfferAlreadyLive;

  /// No description provided for @adTitleRequired.
  ///
  /// In en, this message translates to:
  /// **'Add a title in Myanmar or English.'**
  String get adTitleRequired;

  /// No description provided for @adContactRequired.
  ///
  /// In en, this message translates to:
  /// **'Choose at least one way for tenants to contact you.'**
  String get adContactRequired;

  /// No description provided for @publishMaybeDone.
  ///
  /// In en, this message translates to:
  /// **'We could not confirm the publish. Check My ads: the ad may already be there.'**
  String get publishMaybeDone;

  /// No description provided for @dialogOk.
  ///
  /// In en, this message translates to:
  /// **'OK'**
  String get dialogOk;

  /// No description provided for @wantedBrowseTitle.
  ///
  /// In en, this message translates to:
  /// **'Room requests'**
  String get wantedBrowseTitle;

  /// No description provided for @wantedSignInMessage.
  ///
  /// In en, this message translates to:
  /// **'Sign in to see and post room requests. Requests are shown only to signed-in members.'**
  String get wantedSignInMessage;

  /// No description provided for @wantedBrowseEmptyTitle.
  ///
  /// In en, this message translates to:
  /// **'No requests yet'**
  String get wantedBrowseEmptyTitle;

  /// No description provided for @wantedBrowseEmptyMessage.
  ///
  /// In en, this message translates to:
  /// **'When people post what they are looking for, their requests appear here.'**
  String get wantedBrowseEmptyMessage;

  /// No description provided for @wantedLoadMore.
  ///
  /// In en, this message translates to:
  /// **'Show more requests'**
  String get wantedLoadMore;

  /// No description provided for @wantedDetailTitle.
  ///
  /// In en, this message translates to:
  /// **'Room request'**
  String get wantedDetailTitle;

  /// No description provided for @wantedFindRooms.
  ///
  /// In en, this message translates to:
  /// **'Find rooms like this'**
  String get wantedFindRooms;

  /// No description provided for @wantedSeeRoom.
  ///
  /// In en, this message translates to:
  /// **'See the room'**
  String get wantedSeeRoom;

  /// No description provided for @wantedManage.
  ///
  /// In en, this message translates to:
  /// **'Manage my request'**
  String get wantedManage;

  /// No description provided for @wantedMatchingButton.
  ///
  /// In en, this message translates to:
  /// **'Requests that fit'**
  String get wantedMatchingButton;

  /// No description provided for @wantedMatchingTitle.
  ///
  /// In en, this message translates to:
  /// **'Requests that fit your room'**
  String get wantedMatchingTitle;

  /// No description provided for @wantedMatchingIntro.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =1{1 person is looking for a room like yours.} other{{count} people are looking for a room like yours.}}'**
  String wantedMatchingIntro(int count);

  /// No description provided for @wantedMatchingEmptyTitle.
  ///
  /// In en, this message translates to:
  /// **'No matching requests'**
  String get wantedMatchingEmptyTitle;

  /// No description provided for @wantedMatchingEmptyMessage.
  ///
  /// In en, this message translates to:
  /// **'Nobody has asked for a room like this yet. Check again later.'**
  String get wantedMatchingEmptyMessage;

  /// No description provided for @myWantedTitle.
  ///
  /// In en, this message translates to:
  /// **'My room requests'**
  String get myWantedTitle;

  /// No description provided for @myWantedEmptyTitle.
  ///
  /// In en, this message translates to:
  /// **'Tell people what you need'**
  String get myWantedEmptyTitle;

  /// No description provided for @myWantedEmptyMessage.
  ///
  /// In en, this message translates to:
  /// **'Post a room request or look for a roommate. Advertisers with a matching room can find you.'**
  String get myWantedEmptyMessage;

  /// No description provided for @wantedNew.
  ///
  /// In en, this message translates to:
  /// **'New request'**
  String get wantedNew;

  /// No description provided for @wantedNewTitle.
  ///
  /// In en, this message translates to:
  /// **'Post a request'**
  String get wantedNewTitle;

  /// No description provided for @wantedEditTitle.
  ///
  /// In en, this message translates to:
  /// **'Change request'**
  String get wantedEditTitle;

  /// No description provided for @wantedPostInstead.
  ///
  /// In en, this message translates to:
  /// **'Looking for a room? Post a request'**
  String get wantedPostInstead;

  /// No description provided for @wantedKindLabel.
  ///
  /// In en, this message translates to:
  /// **'What are you looking for?'**
  String get wantedKindLabel;

  /// No description provided for @wantedKindRoomWanted.
  ///
  /// In en, this message translates to:
  /// **'A room for me'**
  String get wantedKindRoomWanted;

  /// No description provided for @wantedKindRoomWantedHint.
  ///
  /// In en, this message translates to:
  /// **'You need a room or bed space.'**
  String get wantedKindRoomWantedHint;

  /// No description provided for @wantedKindRoommateWanted.
  ///
  /// In en, this message translates to:
  /// **'A roommate to rent with'**
  String get wantedKindRoommateWanted;

  /// No description provided for @wantedKindRoommateWantedHint.
  ///
  /// In en, this message translates to:
  /// **'You want to find someone to rent a place together.'**
  String get wantedKindRoommateWantedHint;

  /// No description provided for @wantedKindExistingTenant.
  ///
  /// In en, this message translates to:
  /// **'A flatmate for my place'**
  String get wantedKindExistingTenant;

  /// No description provided for @wantedKindExistingTenantHint.
  ///
  /// In en, this message translates to:
  /// **'You already rent and have a room or bed listed. People can open your listing, which shows you as its advertiser.'**
  String get wantedKindExistingTenantHint;

  /// No description provided for @wantedKindGroup.
  ///
  /// In en, this message translates to:
  /// **'A place for our group'**
  String get wantedKindGroup;

  /// No description provided for @wantedKindGroupHint.
  ///
  /// In en, this message translates to:
  /// **'Two or more people looking to move in together.'**
  String get wantedKindGroupHint;

  /// No description provided for @wantedListingLabel.
  ///
  /// In en, this message translates to:
  /// **'Your listing'**
  String get wantedListingLabel;

  /// No description provided for @wantedNoLiveListing.
  ///
  /// In en, this message translates to:
  /// **'You have no live listing. Publish your room first, then post this request.'**
  String get wantedNoLiveListing;

  /// No description provided for @wantedStationsLabel.
  ///
  /// In en, this message translates to:
  /// **'MRT stations'**
  String get wantedStationsLabel;

  /// No description provided for @wantedStationsHint.
  ///
  /// In en, this message translates to:
  /// **'Optional. Leave empty for anywhere.'**
  String get wantedStationsHint;

  /// No description provided for @wantedAreasLabel.
  ///
  /// In en, this message translates to:
  /// **'Areas'**
  String get wantedAreasLabel;

  /// No description provided for @wantedAreasHint.
  ///
  /// In en, this message translates to:
  /// **'Optional. A room fits if it is near a chosen station or in a chosen area.'**
  String get wantedAreasHint;

  /// No description provided for @wantedChooseAreas.
  ///
  /// In en, this message translates to:
  /// **'Choose areas'**
  String get wantedChooseAreas;

  /// No description provided for @wantedAreasInvalid.
  ///
  /// In en, this message translates to:
  /// **'Check the areas you chose.'**
  String get wantedAreasInvalid;

  /// No description provided for @wantedChooseStations.
  ///
  /// In en, this message translates to:
  /// **'Choose stations or lines'**
  String get wantedChooseStations;

  /// No description provided for @wantedDistanceLabel.
  ///
  /// In en, this message translates to:
  /// **'Distance to the station'**
  String get wantedDistanceLabel;

  /// No description provided for @wantedDistanceDefault.
  ///
  /// In en, this message translates to:
  /// **'Usual distance (1 km)'**
  String get wantedDistanceDefault;

  /// No description provided for @wantedBudgetLabel.
  ///
  /// In en, this message translates to:
  /// **'Budget'**
  String get wantedBudgetLabel;

  /// No description provided for @wantedBudgetMax.
  ///
  /// In en, this message translates to:
  /// **'Most you can pay a month'**
  String get wantedBudgetMax;

  /// No description provided for @wantedBudgetUpTo.
  ///
  /// In en, this message translates to:
  /// **'Up to {amount} {basis}'**
  String wantedBudgetUpTo(String amount, String basis);

  /// No description provided for @wantedBudgetInvalid.
  ///
  /// In en, this message translates to:
  /// **'Enter the most you can pay, for example 900.'**
  String get wantedBudgetInvalid;

  /// No description provided for @wantedDepositInvalid.
  ///
  /// In en, this message translates to:
  /// **'Enter the deposit as a number, or leave it empty.'**
  String get wantedDepositInvalid;

  /// No description provided for @wantedMoveInLabel.
  ///
  /// In en, this message translates to:
  /// **'Move-in date'**
  String get wantedMoveInLabel;

  /// No description provided for @wantedMoveInFrom.
  ///
  /// In en, this message translates to:
  /// **'Move in from {date}'**
  String wantedMoveInFrom(String date);

  /// No description provided for @wantedMoveInFlexible.
  ///
  /// In en, this message translates to:
  /// **'{date}, give or take {days} days'**
  String wantedMoveInFlexible(String date, int days);

  /// No description provided for @wantedExactDate.
  ///
  /// In en, this message translates to:
  /// **'Exact date'**
  String get wantedExactDate;

  /// No description provided for @wantedFlexibleDays.
  ///
  /// In en, this message translates to:
  /// **'{days, plural, other{Flexible by {days} days}}'**
  String wantedFlexibleDays(int days);

  /// No description provided for @wantedMoveInInvalid.
  ///
  /// In en, this message translates to:
  /// **'Choose a move-in date from today up to a year ahead.'**
  String get wantedMoveInInvalid;

  /// No description provided for @wantedRepostMoveIn.
  ///
  /// In en, this message translates to:
  /// **'Confirm your move-in date'**
  String get wantedRepostMoveIn;

  /// No description provided for @wantedPeopleLabel.
  ///
  /// In en, this message translates to:
  /// **'People moving in'**
  String get wantedPeopleLabel;

  /// No description provided for @wantedPeople.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =1{1 person} other{{count} people}}'**
  String wantedPeople(int count);

  /// No description provided for @wantedFewer.
  ///
  /// In en, this message translates to:
  /// **'Fewer people'**
  String get wantedFewer;

  /// No description provided for @wantedMore.
  ///
  /// In en, this message translates to:
  /// **'More people'**
  String get wantedMore;

  /// No description provided for @wantedMaxSharingLabel.
  ///
  /// In en, this message translates to:
  /// **'Most people sharing the room'**
  String get wantedMaxSharingLabel;

  /// No description provided for @wantedLeaseLabel.
  ///
  /// In en, this message translates to:
  /// **'Lease length'**
  String get wantedLeaseLabel;

  /// No description provided for @wantedLeaseMonths.
  ///
  /// In en, this message translates to:
  /// **'{months, plural, =1{1 month} other{{months} months}}'**
  String wantedLeaseMonths(int months);

  /// No description provided for @wantedAny.
  ///
  /// In en, this message translates to:
  /// **'Any'**
  String get wantedAny;

  /// No description provided for @wantedAboutMeLabel.
  ///
  /// In en, this message translates to:
  /// **'About me'**
  String get wantedAboutMeLabel;

  /// No description provided for @wantedLookingForLabel.
  ///
  /// In en, this message translates to:
  /// **'I prefer'**
  String get wantedLookingForLabel;

  /// No description provided for @wantedAmenitiesLabel.
  ///
  /// In en, this message translates to:
  /// **'Amenities I would like'**
  String get wantedAmenitiesLabel;

  /// No description provided for @wantedAmenitiesHint.
  ///
  /// In en, this message translates to:
  /// **'Owners see these. Rooms that do not state them are still found for you.'**
  String get wantedAmenitiesHint;

  /// No description provided for @wantedLifestyleHint.
  ///
  /// In en, this message translates to:
  /// **'Only everyday habits. Do not ask for or describe race, religion, nationality, gender or age.'**
  String get wantedLifestyleHint;

  /// No description provided for @wantedDescriptionLabel.
  ///
  /// In en, this message translates to:
  /// **'A few words'**
  String get wantedDescriptionLabel;

  /// No description provided for @wantedDescriptionHint.
  ///
  /// In en, this message translates to:
  /// **'Write in Myanmar, English or both. No names of people, phone numbers or links: requests that have them wait for a check.'**
  String get wantedDescriptionHint;

  /// No description provided for @wantedDescriptionMy.
  ///
  /// In en, this message translates to:
  /// **'In Myanmar'**
  String get wantedDescriptionMy;

  /// No description provided for @wantedDescriptionEn.
  ///
  /// In en, this message translates to:
  /// **'In English'**
  String get wantedDescriptionEn;

  /// No description provided for @wantedDescriptionRequired.
  ///
  /// In en, this message translates to:
  /// **'Write a few words about yourself in Myanmar or English.'**
  String get wantedDescriptionRequired;

  /// No description provided for @wantedContactLabel.
  ///
  /// In en, this message translates to:
  /// **'How people may contact you'**
  String get wantedContactLabel;

  /// No description provided for @wantedPost.
  ///
  /// In en, this message translates to:
  /// **'Post request'**
  String get wantedPost;

  /// No description provided for @wantedSave.
  ///
  /// In en, this message translates to:
  /// **'Save changes'**
  String get wantedSave;

  /// No description provided for @wantedSaved.
  ///
  /// In en, this message translates to:
  /// **'Your request is live.'**
  String get wantedSaved;

  /// No description provided for @wantedHeldForReview.
  ///
  /// In en, this message translates to:
  /// **'Saved. A moderator checks your request before it is shown.'**
  String get wantedHeldForReview;

  /// No description provided for @wantedStateFound.
  ///
  /// In en, this message translates to:
  /// **'Found'**
  String get wantedStateFound;

  /// No description provided for @wantedEdit.
  ///
  /// In en, this message translates to:
  /// **'Edit'**
  String get wantedEdit;

  /// No description provided for @wantedPause.
  ///
  /// In en, this message translates to:
  /// **'Pause'**
  String get wantedPause;

  /// No description provided for @wantedResume.
  ///
  /// In en, this message translates to:
  /// **'Show again'**
  String get wantedResume;

  /// No description provided for @wantedMarkFound.
  ///
  /// In en, this message translates to:
  /// **'I found a place'**
  String get wantedMarkFound;

  /// No description provided for @wantedArchive.
  ///
  /// In en, this message translates to:
  /// **'Close'**
  String get wantedArchive;

  /// No description provided for @wantedResubmit.
  ///
  /// In en, this message translates to:
  /// **'Send for review again'**
  String get wantedResubmit;

  /// No description provided for @wantedRepost.
  ///
  /// In en, this message translates to:
  /// **'Repost'**
  String get wantedRepost;

  /// No description provided for @wantedReposted.
  ///
  /// In en, this message translates to:
  /// **'Your request is shown again for another period.'**
  String get wantedReposted;

  /// No description provided for @wantedDelete.
  ///
  /// In en, this message translates to:
  /// **'Delete'**
  String get wantedDelete;

  /// No description provided for @wantedDeleteTitle.
  ///
  /// In en, this message translates to:
  /// **'Delete this request?'**
  String get wantedDeleteTitle;

  /// No description provided for @wantedDeleteMessage.
  ///
  /// In en, this message translates to:
  /// **'It is removed from your list and cannot be shown again.'**
  String get wantedDeleteMessage;

  /// No description provided for @wantedExpiresOn.
  ///
  /// In en, this message translates to:
  /// **'Shown until {date}'**
  String wantedExpiresOn(String date);

  /// No description provided for @wantedPausedMessage.
  ///
  /// In en, this message translates to:
  /// **'Paused: nobody sees this request until you show it again.'**
  String get wantedPausedMessage;

  /// No description provided for @wantedExistingTenantLine.
  ///
  /// In en, this message translates to:
  /// **'Looking for a flatmate for a listed room'**
  String get wantedExistingTenantLine;

  /// No description provided for @wantedOpenAdsLimit.
  ///
  /// In en, this message translates to:
  /// **'You have the most open requests allowed. Close one first.'**
  String get wantedOpenAdsLimit;

  /// No description provided for @wantedEmailUnverified.
  ///
  /// In en, this message translates to:
  /// **'Verify your email address before posting a request.'**
  String get wantedEmailUnverified;

  /// No description provided for @wantedAccountClosing.
  ///
  /// In en, this message translates to:
  /// **'Your account is being deleted. Cancel the deletion to post or show requests.'**
  String get wantedAccountClosing;

  /// No description provided for @wantedListingInvalid.
  ///
  /// In en, this message translates to:
  /// **'Choose one of your own live listings.'**
  String get wantedListingInvalid;

  /// No description provided for @wantedReviewProtectedAttribute.
  ///
  /// In en, this message translates to:
  /// **'The text mentions race, religion, nationality, sex or age. A moderator checks that it describes you and does not exclude people.'**
  String get wantedReviewProtectedAttribute;

  /// No description provided for @wantedDescriptionMyInvalid.
  ///
  /// In en, this message translates to:
  /// **'The Myanmar description has no Myanmar text. Write it in Myanmar, or use the English field.'**
  String get wantedDescriptionMyInvalid;

  /// No description provided for @wantedDescriptionTooLong.
  ///
  /// In en, this message translates to:
  /// **'The description is too long. Shorten it a little.'**
  String get wantedDescriptionTooLong;

  /// No description provided for @wantedDescriptionInvalid.
  ///
  /// In en, this message translates to:
  /// **'The description contains hidden characters. Retype it without copying from elsewhere.'**
  String get wantedDescriptionInvalid;

  /// No description provided for @wantedStationsInvalid.
  ///
  /// In en, this message translates to:
  /// **'Check the stations, lines and distance you chose.'**
  String get wantedStationsInvalid;

  /// No description provided for @wantedLifestyleInvalid.
  ///
  /// In en, this message translates to:
  /// **'One of the lifestyle choices is no longer offered. Choose again.'**
  String get wantedLifestyleInvalid;

  /// No description provided for @wantedGroupSizeInvalid.
  ///
  /// In en, this message translates to:
  /// **'A group is 2 to 8 people.'**
  String get wantedGroupSizeInvalid;

  /// No description provided for @wantedCheckFields.
  ///
  /// In en, this message translates to:
  /// **'Some details could not be saved. Check the form and try again.'**
  String get wantedCheckFields;

  /// No description provided for @savedSignInMessage.
  ///
  /// In en, this message translates to:
  /// **'Sign in to save rooms and searches. They are kept with your account on all your phones.'**
  String get savedSignInMessage;

  /// No description provided for @savedRoomsTab.
  ///
  /// In en, this message translates to:
  /// **'Rooms'**
  String get savedRoomsTab;

  /// No description provided for @savedSearchesTab.
  ///
  /// In en, this message translates to:
  /// **'Searches'**
  String get savedSearchesTab;

  /// No description provided for @savedRoomsEmptyTitle.
  ///
  /// In en, this message translates to:
  /// **'No saved rooms yet'**
  String get savedRoomsEmptyTitle;

  /// No description provided for @savedRoomsEmptyMessage.
  ///
  /// In en, this message translates to:
  /// **'Tap the heart on a room to keep it here.'**
  String get savedRoomsEmptyMessage;

  /// No description provided for @savedRoomUnavailableTitle.
  ///
  /// In en, this message translates to:
  /// **'No longer available'**
  String get savedRoomUnavailableTitle;

  /// No description provided for @savedRoomUnavailableMessage.
  ///
  /// In en, this message translates to:
  /// **'This room was rented out, expired or removed.'**
  String get savedRoomUnavailableMessage;

  /// No description provided for @savedRemove.
  ///
  /// In en, this message translates to:
  /// **'Remove'**
  String get savedRemove;

  /// No description provided for @savedSearchesEmptyTitle.
  ///
  /// In en, this message translates to:
  /// **'No saved searches yet'**
  String get savedSearchesEmptyTitle;

  /// No description provided for @savedSearchesEmptyMessage.
  ///
  /// In en, this message translates to:
  /// **'Save a search from the results to be told about new rooms that fit.'**
  String get savedSearchesEmptyMessage;

  /// No description provided for @alertFrequencyInstant.
  ///
  /// In en, this message translates to:
  /// **'Right away'**
  String get alertFrequencyInstant;

  /// No description provided for @alertFrequencyDaily.
  ///
  /// In en, this message translates to:
  /// **'Once a day'**
  String get alertFrequencyDaily;

  /// No description provided for @savedSearchAlertsOn.
  ///
  /// In en, this message translates to:
  /// **'Alerts: {frequency}'**
  String savedSearchAlertsOn(String frequency);

  /// No description provided for @savedSearchAlertsOff.
  ///
  /// In en, this message translates to:
  /// **'Alerts off'**
  String get savedSearchAlertsOff;

  /// No description provided for @savedSearchOptions.
  ///
  /// In en, this message translates to:
  /// **'Search options'**
  String get savedSearchOptions;

  /// No description provided for @savedSearchDeleteTitle.
  ///
  /// In en, this message translates to:
  /// **'Remove this search?'**
  String get savedSearchDeleteTitle;

  /// No description provided for @savedSearchDeleteMessage.
  ///
  /// In en, this message translates to:
  /// **'\"{name}\" and its alerts will be removed.'**
  String savedSearchDeleteMessage(String name);

  /// No description provided for @savedSearchTurnAlertsOff.
  ///
  /// In en, this message translates to:
  /// **'Turn alerts off'**
  String get savedSearchTurnAlertsOff;

  /// No description provided for @savedSearchTurnAlertsOn.
  ///
  /// In en, this message translates to:
  /// **'Turn alerts on'**
  String get savedSearchTurnAlertsOn;

  /// No description provided for @savedRemoveRoom.
  ///
  /// In en, this message translates to:
  /// **'Remove from saved'**
  String get savedRemoveRoom;

  /// No description provided for @savedSaveRoom.
  ///
  /// In en, this message translates to:
  /// **'Save room'**
  String get savedSaveRoom;

  /// No description provided for @savedSearchSignInMessage.
  ///
  /// In en, this message translates to:
  /// **'Sign in to save searches and get alerts.'**
  String get savedSearchSignInMessage;

  /// No description provided for @savedSearchSaved.
  ///
  /// In en, this message translates to:
  /// **'Search saved. We will tell you about new rooms that fit.'**
  String get savedSearchSaved;

  /// No description provided for @savedSearchDialogTitle.
  ///
  /// In en, this message translates to:
  /// **'Save search'**
  String get savedSearchDialogTitle;

  /// No description provided for @savedSearchNameLabel.
  ///
  /// In en, this message translates to:
  /// **'Name'**
  String get savedSearchNameLabel;

  /// No description provided for @savedSearchNameHint.
  ///
  /// In en, this message translates to:
  /// **'For example: Near work'**
  String get savedSearchNameHint;

  /// No description provided for @savedSearchAlertLabel.
  ///
  /// In en, this message translates to:
  /// **'Tell me about new rooms'**
  String get savedSearchAlertLabel;

  /// No description provided for @savedSearchAlertHint.
  ///
  /// In en, this message translates to:
  /// **'Alerts are free. No pushes between 22:00 and 08:00; they wait until morning.'**
  String get savedSearchAlertHint;

  /// No description provided for @savedSearchSave.
  ///
  /// In en, this message translates to:
  /// **'Save'**
  String get savedSearchSave;

  /// No description provided for @savedRoomsLimit.
  ///
  /// In en, this message translates to:
  /// **'You have saved the most rooms allowed. Remove some first.'**
  String get savedRoomsLimit;

  /// No description provided for @savedSearchesLimit.
  ///
  /// In en, this message translates to:
  /// **'You have saved the most searches allowed. Remove one first.'**
  String get savedSearchesLimit;

  /// No description provided for @inboxTitle.
  ///
  /// In en, this message translates to:
  /// **'Notifications'**
  String get inboxTitle;

  /// No description provided for @inboxMarkAllRead.
  ///
  /// In en, this message translates to:
  /// **'Mark all as read'**
  String get inboxMarkAllRead;

  /// No description provided for @inboxSignInMessage.
  ///
  /// In en, this message translates to:
  /// **'Sign in to see alerts about new rooms and your ads.'**
  String get inboxSignInMessage;

  /// No description provided for @inboxEmptyTitle.
  ///
  /// In en, this message translates to:
  /// **'Nothing here yet'**
  String get inboxEmptyTitle;

  /// No description provided for @inboxEmptyMessage.
  ///
  /// In en, this message translates to:
  /// **'Alerts for your saved searches and your ads will appear here.'**
  String get inboxEmptyMessage;

  /// No description provided for @inboxLoadMore.
  ///
  /// In en, this message translates to:
  /// **'Show older notifications'**
  String get inboxLoadMore;

  /// No description provided for @inboxSavedSearchTitle.
  ///
  /// In en, this message translates to:
  /// **'New room for \"{name}\"'**
  String inboxSavedSearchTitle(String name);

  /// No description provided for @inboxSavedSearchMessage.
  ///
  /// In en, this message translates to:
  /// **'A new room fits your saved search.'**
  String get inboxSavedSearchMessage;

  /// No description provided for @inboxWantedTitle.
  ///
  /// In en, this message translates to:
  /// **'Someone is looking for a room like yours'**
  String get inboxWantedTitle;

  /// No description provided for @inboxWantedMessage.
  ///
  /// In en, this message translates to:
  /// **'A new room request fits one of your ads.'**
  String get inboxWantedMessage;

  /// No description provided for @inboxExpiryTitle.
  ///
  /// In en, this message translates to:
  /// **'Your ad expires soon'**
  String get inboxExpiryTitle;

  /// No description provided for @inboxExpiryMessage.
  ///
  /// In en, this message translates to:
  /// **'Repost it to keep it online, or mark it as rented.'**
  String get inboxExpiryMessage;

  /// No description provided for @inboxAskMessage.
  ///
  /// In en, this message translates to:
  /// **'Tap to answer. Without an answer the ad will be paused.'**
  String get inboxAskMessage;

  /// No description provided for @inboxPausedTitle.
  ///
  /// In en, this message translates to:
  /// **'Your ad is paused'**
  String get inboxPausedTitle;

  /// No description provided for @inboxPausedMessage.
  ///
  /// In en, this message translates to:
  /// **'Still available? Tap to show it again.'**
  String get inboxPausedMessage;

  /// No description provided for @inboxUnread.
  ///
  /// In en, this message translates to:
  /// **'Unread'**
  String get inboxUnread;

  /// No description provided for @inboxBellUnread.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =1{Notifications, 1 unread} other{Notifications, {count} unread}}'**
  String inboxBellUnread(int count);

  /// No description provided for @notificationSettingsTitle.
  ///
  /// In en, this message translates to:
  /// **'Notifications'**
  String get notificationSettingsTitle;

  /// No description provided for @notificationSettingsOpen.
  ///
  /// In en, this message translates to:
  /// **'Notification settings'**
  String get notificationSettingsOpen;

  /// No description provided for @notificationSettingsSubtitle.
  ///
  /// In en, this message translates to:
  /// **'Alerts on this phone'**
  String get notificationSettingsSubtitle;

  /// No description provided for @notificationSettingsIntro.
  ///
  /// In en, this message translates to:
  /// **'Choose which alerts come to your phone. Your inbox keeps all of them.'**
  String get notificationSettingsIntro;

  /// No description provided for @notificationBlocked.
  ///
  /// In en, this message translates to:
  /// **'Your phone does not show notifications from TohEain. Allow them in the phone\'s settings.'**
  String get notificationBlocked;

  /// No description provided for @notificationBlockedButton.
  ///
  /// In en, this message translates to:
  /// **'Open phone settings'**
  String get notificationBlockedButton;

  /// No description provided for @notificationHelpTitle.
  ///
  /// In en, this message translates to:
  /// **'Notifications do not arrive?'**
  String get notificationHelpTitle;

  /// No description provided for @notificationHelp.
  ///
  /// In en, this message translates to:
  /// **'Some phones, such as vivo, Xiaomi, Redmi and Oppo, stop apps in the background. Then nothing arrives until you open TohEain again. In the phone\'s settings for TohEain, allow Autostart and background battery use.'**
  String get notificationHelp;

  /// No description provided for @notificationPushEnabled.
  ///
  /// In en, this message translates to:
  /// **'Phone notifications'**
  String get notificationPushEnabled;

  /// No description provided for @notificationQuietHours.
  ///
  /// In en, this message translates to:
  /// **'None between 22:00 and 08:00 Singapore time.'**
  String get notificationQuietHours;

  /// No description provided for @notificationSavedSearches.
  ///
  /// In en, this message translates to:
  /// **'New rooms for saved searches'**
  String get notificationSavedSearches;

  /// No description provided for @notificationWanted.
  ///
  /// In en, this message translates to:
  /// **'People looking for a room like yours'**
  String get notificationWanted;

  /// No description provided for @notificationExpiry.
  ///
  /// In en, this message translates to:
  /// **'Reminders about my ads'**
  String get notificationExpiry;

  /// No description provided for @messagesSignInMessage.
  ///
  /// In en, this message translates to:
  /// **'Sign in to message advertisers and people looking for rooms. Messaging is free.'**
  String get messagesSignInMessage;

  /// No description provided for @messagesEmptyTitle.
  ///
  /// In en, this message translates to:
  /// **'No messages yet'**
  String get messagesEmptyTitle;

  /// No description provided for @messagesEmptyMessage.
  ///
  /// In en, this message translates to:
  /// **'Open a room or a room request and tap Message to start a conversation.'**
  String get messagesEmptyMessage;

  /// No description provided for @messagesLoadMore.
  ///
  /// In en, this message translates to:
  /// **'Show older conversations'**
  String get messagesLoadMore;

  /// No description provided for @messagesRoomRequest.
  ///
  /// In en, this message translates to:
  /// **'Room request'**
  String get messagesRoomRequest;

  /// No description provided for @messagesYourRoomRequest.
  ///
  /// In en, this message translates to:
  /// **'Your room request'**
  String get messagesYourRoomRequest;

  /// Read aloud by screen readers after a message, with its date
  ///
  /// In en, this message translates to:
  /// **'The other person: {text}'**
  String messagesOther(String text);

  /// No description provided for @messagesYou.
  ///
  /// In en, this message translates to:
  /// **'You: {text}'**
  String messagesYou(String text);

  /// No description provided for @messagesUnread.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =1{1 unread message} other{{count} unread messages}}'**
  String messagesUnread(int count);

  /// No description provided for @messagesHide.
  ///
  /// In en, this message translates to:
  /// **'Remove from list'**
  String get messagesHide;

  /// No description provided for @messagesHidden.
  ///
  /// In en, this message translates to:
  /// **'Conversation removed. It comes back if a new message arrives.'**
  String get messagesHidden;

  /// No description provided for @messagesErrorBlocked.
  ///
  /// In en, this message translates to:
  /// **'You cannot message this person.'**
  String get messagesErrorBlocked;

  /// No description provided for @messagesErrorOffensive.
  ///
  /// In en, this message translates to:
  /// **'Not sent: the message has a word that is not allowed. Change it and send it again.'**
  String get messagesErrorOffensive;

  /// No description provided for @messagesErrorLimit.
  ///
  /// In en, this message translates to:
  /// **'You have started the most conversations allowed today. Try again tomorrow.'**
  String get messagesErrorLimit;

  /// No description provided for @messagesErrorUnverified.
  ///
  /// In en, this message translates to:
  /// **'Verify your email address before contacting someone new.'**
  String get messagesErrorUnverified;

  /// No description provided for @messagesErrorOwnAd.
  ///
  /// In en, this message translates to:
  /// **'This is your own ad, so you cannot contact yourself about it.'**
  String get messagesErrorOwnAd;

  /// No description provided for @messagesErrorNotOffered.
  ///
  /// In en, this message translates to:
  /// **'This advertiser does not take messages in the app.'**
  String get messagesErrorNotOffered;

  /// No description provided for @messagesErrorUnavailable.
  ///
  /// In en, this message translates to:
  /// **'This ad is no longer available.'**
  String get messagesErrorUnavailable;

  /// No description provided for @messagesErrorClosing.
  ///
  /// In en, this message translates to:
  /// **'Your account is being deleted, so you cannot send messages.'**
  String get messagesErrorClosing;

  /// No description provided for @messagesErrorCharacters.
  ///
  /// In en, this message translates to:
  /// **'The message has characters that cannot be sent.'**
  String get messagesErrorCharacters;

  /// No description provided for @messagesErrorTooFast.
  ///
  /// In en, this message translates to:
  /// **'You are sending too fast. Wait a moment.'**
  String get messagesErrorTooFast;

  /// No description provided for @messagesSendFailed.
  ///
  /// In en, this message translates to:
  /// **'The message was not sent. Try again.'**
  String get messagesSendFailed;

  /// No description provided for @messagesCannotSend.
  ///
  /// In en, this message translates to:
  /// **'You can no longer send messages in this conversation.'**
  String get messagesCannotSend;

  /// No description provided for @messagesLoadOlder.
  ///
  /// In en, this message translates to:
  /// **'Show earlier messages'**
  String get messagesLoadOlder;

  /// No description provided for @messagesSeen.
  ///
  /// In en, this message translates to:
  /// **'Seen'**
  String get messagesSeen;

  /// No description provided for @messagesOptions.
  ///
  /// In en, this message translates to:
  /// **'Message options'**
  String get messagesOptions;

  /// No description provided for @messagesReply.
  ///
  /// In en, this message translates to:
  /// **'Reply'**
  String get messagesReply;

  /// No description provided for @messagesCancelReply.
  ///
  /// In en, this message translates to:
  /// **'Cancel the reply'**
  String get messagesCancelReply;

  /// No description provided for @messagesReactWith.
  ///
  /// In en, this message translates to:
  /// **'React with {emoji}'**
  String messagesReactWith(String emoji);

  /// No description provided for @messagesDeleteForMe.
  ///
  /// In en, this message translates to:
  /// **'Delete for me'**
  String get messagesDeleteForMe;

  /// No description provided for @messagesDeleteTitle.
  ///
  /// In en, this message translates to:
  /// **'Delete this message for you?'**
  String get messagesDeleteTitle;

  /// No description provided for @messagesDeleteMessage.
  ///
  /// In en, this message translates to:
  /// **'You will not see it any more. The other person still can.'**
  String get messagesDeleteMessage;

  /// No description provided for @messagesQuoteDeleted.
  ///
  /// In en, this message translates to:
  /// **'You deleted this message'**
  String get messagesQuoteDeleted;

  /// No description provided for @messagesActionFailed.
  ///
  /// In en, this message translates to:
  /// **'That did not work. Try again.'**
  String get messagesActionFailed;

  /// No description provided for @messagesErrorGone.
  ///
  /// In en, this message translates to:
  /// **'This message is no longer here.'**
  String get messagesErrorGone;

  /// No description provided for @messagesEdit.
  ///
  /// In en, this message translates to:
  /// **'Edit'**
  String get messagesEdit;

  /// No description provided for @messagesEditing.
  ///
  /// In en, this message translates to:
  /// **'Edit message'**
  String get messagesEditing;

  /// No description provided for @messagesCancelEdit.
  ///
  /// In en, this message translates to:
  /// **'Stop editing'**
  String get messagesCancelEdit;

  /// No description provided for @messagesEdited.
  ///
  /// In en, this message translates to:
  /// **'Edited'**
  String get messagesEdited;

  /// No description provided for @messagesDeleteForAll.
  ///
  /// In en, this message translates to:
  /// **'Delete for everyone'**
  String get messagesDeleteForAll;

  /// No description provided for @messagesDeleteAllTitle.
  ///
  /// In en, this message translates to:
  /// **'Delete this message for both of you?'**
  String get messagesDeleteAllTitle;

  /// No description provided for @messagesDeleteAllMessage.
  ///
  /// In en, this message translates to:
  /// **'You will both see \"This message was deleted\". If the other person reports this chat, our staff can still read it.'**
  String get messagesDeleteAllMessage;

  /// No description provided for @messagesDeleted.
  ///
  /// In en, this message translates to:
  /// **'This message was deleted'**
  String get messagesDeleted;

  /// No description provided for @messagesErrorEditClosed.
  ///
  /// In en, this message translates to:
  /// **'This message can no longer be edited.'**
  String get messagesErrorEditClosed;

  /// No description provided for @messagesPin.
  ///
  /// In en, this message translates to:
  /// **'Pin to the top'**
  String get messagesPin;

  /// No description provided for @messagesUnpin.
  ///
  /// In en, this message translates to:
  /// **'Unpin from the top'**
  String get messagesUnpin;

  /// No description provided for @messagesPinned.
  ///
  /// In en, this message translates to:
  /// **'Pinned'**
  String get messagesPinned;

  /// No description provided for @messagesErrorPinLimit.
  ///
  /// In en, this message translates to:
  /// **'You cannot pin any more chats. Unpin one first.'**
  String get messagesErrorPinLimit;

  /// No description provided for @messagesStar.
  ///
  /// In en, this message translates to:
  /// **'Add a star'**
  String get messagesStar;

  /// No description provided for @messagesUnstar.
  ///
  /// In en, this message translates to:
  /// **'Remove the star'**
  String get messagesUnstar;

  /// No description provided for @messagesStarred.
  ///
  /// In en, this message translates to:
  /// **'With a star'**
  String get messagesStarred;

  /// No description provided for @messagesStarredTitle.
  ///
  /// In en, this message translates to:
  /// **'Starred messages'**
  String get messagesStarredTitle;

  /// No description provided for @messagesStarredEmptyTitle.
  ///
  /// In en, this message translates to:
  /// **'No starred messages yet'**
  String get messagesStarredEmptyTitle;

  /// No description provided for @messagesStarredEmptyMessage.
  ///
  /// In en, this message translates to:
  /// **'Press and hold a message in a chat and tap \"Add a star\", for example on an address or a viewing time. You find it here again. Only you can see your stars.'**
  String get messagesStarredEmptyMessage;

  /// No description provided for @messagesSafety.
  ///
  /// In en, this message translates to:
  /// **'Never pay a deposit or rent before you have seen the room and met the advertiser. Report anyone who asks.'**
  String get messagesSafety;

  /// No description provided for @messagesComposerHint.
  ///
  /// In en, this message translates to:
  /// **'Write a message'**
  String get messagesComposerHint;

  /// No description provided for @messagesSend.
  ///
  /// In en, this message translates to:
  /// **'Send'**
  String get messagesSend;

  /// No description provided for @messagesMoreActions.
  ///
  /// In en, this message translates to:
  /// **'More actions'**
  String get messagesMoreActions;

  /// No description provided for @messagesViewListing.
  ///
  /// In en, this message translates to:
  /// **'View the room'**
  String get messagesViewListing;

  /// No description provided for @messagesViewRequest.
  ///
  /// In en, this message translates to:
  /// **'View the request'**
  String get messagesViewRequest;

  /// No description provided for @messagesReport.
  ///
  /// In en, this message translates to:
  /// **'Report'**
  String get messagesReport;

  /// No description provided for @messagesReportConversation.
  ///
  /// In en, this message translates to:
  /// **'Report this chat'**
  String get messagesReportConversation;

  /// No description provided for @messagesBlock.
  ///
  /// In en, this message translates to:
  /// **'Block'**
  String get messagesBlock;

  /// No description provided for @messagesBlockConfirmTitle.
  ///
  /// In en, this message translates to:
  /// **'Block this person?'**
  String get messagesBlockConfirmTitle;

  /// No description provided for @messagesBlockConfirmMessage.
  ///
  /// In en, this message translates to:
  /// **'Neither of you will be able to message the other.'**
  String get messagesBlockConfirmMessage;

  /// No description provided for @messagesBlocked.
  ///
  /// In en, this message translates to:
  /// **'Blocked. To undo this, go to Account, then Blocked people.'**
  String get messagesBlocked;

  /// No description provided for @messagesReportSent.
  ///
  /// In en, this message translates to:
  /// **'Thank you. We will review your report.'**
  String get messagesReportSent;

  /// No description provided for @messagesReportTitle.
  ///
  /// In en, this message translates to:
  /// **'Why are you reporting this?'**
  String get messagesReportTitle;

  /// No description provided for @messagesReportSpam.
  ///
  /// In en, this message translates to:
  /// **'Spam'**
  String get messagesReportSpam;

  /// No description provided for @messagesReportScam.
  ///
  /// In en, this message translates to:
  /// **'Scam or asking for money'**
  String get messagesReportScam;

  /// No description provided for @messagesReportHarassment.
  ///
  /// In en, this message translates to:
  /// **'Harassment'**
  String get messagesReportHarassment;

  /// No description provided for @messagesReportOther.
  ///
  /// In en, this message translates to:
  /// **'Something else'**
  String get messagesReportOther;

  /// No description provided for @messagesReportAlsoBlock.
  ///
  /// In en, this message translates to:
  /// **'Also block this person'**
  String get messagesReportAlsoBlock;

  /// No description provided for @messagesNewTitle.
  ///
  /// In en, this message translates to:
  /// **'New message'**
  String get messagesNewTitle;

  /// No description provided for @messagesFirstHint.
  ///
  /// In en, this message translates to:
  /// **'Introduce yourself and ask about the room. Your email and phone number are not shared.'**
  String get messagesFirstHint;

  /// No description provided for @messagesFirstHintRequest.
  ///
  /// In en, this message translates to:
  /// **'Tell them about your room. Your email and phone number are not shared.'**
  String get messagesFirstHintRequest;

  /// No description provided for @messagesStarters.
  ///
  /// In en, this message translates to:
  /// **'Tap to add to your message. You can change it before sending.'**
  String get messagesStarters;

  /// No description provided for @messagesAdSays.
  ///
  /// In en, this message translates to:
  /// **'The ad already says'**
  String get messagesAdSays;

  /// No description provided for @messagesAdSaysHint.
  ///
  /// In en, this message translates to:
  /// **'Is that enough? Tap the question again to take it out of your message.'**
  String get messagesAdSaysHint;

  /// No description provided for @messagesAnswerAvailable.
  ///
  /// In en, this message translates to:
  /// **'Yes, the room is still available.'**
  String get messagesAnswerAvailable;

  /// No description provided for @messagesAnswerViewing.
  ///
  /// In en, this message translates to:
  /// **'When would you like to come?'**
  String get messagesAnswerViewing;

  /// No description provided for @messagesAnswerPeople.
  ///
  /// In en, this message translates to:
  /// **'How many people will stay?'**
  String get messagesAnswerPeople;

  /// No description provided for @messagesAnswerLater.
  ///
  /// In en, this message translates to:
  /// **'Thank you, I will answer soon.'**
  String get messagesAnswerLater;

  /// No description provided for @messagesAnswerRented.
  ///
  /// In en, this message translates to:
  /// **'Sorry, the room is already rented.'**
  String get messagesAnswerRented;

  /// No description provided for @messagesAnswers.
  ///
  /// In en, this message translates to:
  /// **'Suggested answers'**
  String get messagesAnswers;

  /// No description provided for @messagesAnswerWhen.
  ///
  /// In en, this message translates to:
  /// **'Yes. Which day and time suits you?'**
  String get messagesAnswerWhen;

  /// No description provided for @messagesAnswerOtherDay.
  ///
  /// In en, this message translates to:
  /// **'Sorry, is another day possible?'**
  String get messagesAnswerOtherDay;

  /// No description provided for @messagesAnswerWelcome.
  ///
  /// In en, this message translates to:
  /// **'You are welcome.'**
  String get messagesAnswerWelcome;

  /// No description provided for @messagesAnswerThanks.
  ///
  /// In en, this message translates to:
  /// **'Thank you.'**
  String get messagesAnswerThanks;

  /// No description provided for @messagesAnswerTellingThanks.
  ///
  /// In en, this message translates to:
  /// **'Thank you for telling me.'**
  String get messagesAnswerTellingThanks;

  /// No description provided for @messagesAnswerSeeFirst.
  ///
  /// In en, this message translates to:
  /// **'I would like to see the room first.'**
  String get messagesAnswerSeeFirst;

  /// No description provided for @messagesAnswerEvening.
  ///
  /// In en, this message translates to:
  /// **'Can I come this evening?'**
  String get messagesAnswerEvening;

  /// No description provided for @messagesAnswerWeekend.
  ///
  /// In en, this message translates to:
  /// **'Can I come this weekend?'**
  String get messagesAnswerWeekend;

  /// No description provided for @messagesAnswerOnePerson.
  ///
  /// In en, this message translates to:
  /// **'One person.'**
  String get messagesAnswerOnePerson;

  /// No description provided for @messagesAnswerTwoPeople.
  ///
  /// In en, this message translates to:
  /// **'Two people.'**
  String get messagesAnswerTwoPeople;

  /// No description provided for @messagesAskAvailable.
  ///
  /// In en, this message translates to:
  /// **'Is the room still available?'**
  String get messagesAskAvailable;

  /// No description provided for @messagesAskViewing.
  ///
  /// In en, this message translates to:
  /// **'When can I come and see the room?'**
  String get messagesAskViewing;

  /// No description provided for @messagesAskPeople.
  ///
  /// In en, this message translates to:
  /// **'How many people live in the home?'**
  String get messagesAskPeople;

  /// No description provided for @messagesAskUtilities.
  ///
  /// In en, this message translates to:
  /// **'Are water, electricity and Wi-Fi included in the rent?'**
  String get messagesAskUtilities;

  /// No description provided for @messagesAskCooking.
  ///
  /// In en, this message translates to:
  /// **'Can I cook at home?'**
  String get messagesAskCooking;

  /// No description provided for @messagesOfferRoom.
  ///
  /// In en, this message translates to:
  /// **'I have a room for rent. Are you still looking?'**
  String get messagesOfferRoom;

  /// No description provided for @messagesOfferMoveIn.
  ///
  /// In en, this message translates to:
  /// **'When would you like to move in?'**
  String get messagesOfferMoveIn;

  /// No description provided for @messagesOfferViewing.
  ///
  /// In en, this message translates to:
  /// **'Would you like to come and see the room?'**
  String get messagesOfferViewing;

  /// No description provided for @contactTitle.
  ///
  /// In en, this message translates to:
  /// **'Contact the advertiser'**
  String get contactTitle;

  /// No description provided for @contactSignIn.
  ///
  /// In en, this message translates to:
  /// **'Sign in to message the advertiser or see their contact details.'**
  String get contactSignIn;

  /// No description provided for @contactMessage.
  ///
  /// In en, this message translates to:
  /// **'Message in the app'**
  String get contactMessage;

  /// No description provided for @contactShowDetails.
  ///
  /// In en, this message translates to:
  /// **'Show contact details'**
  String get contactShowDetails;

  /// No description provided for @whatsAppCheckButton.
  ///
  /// In en, this message translates to:
  /// **'Confirm on WhatsApp'**
  String get whatsAppCheckButton;

  /// No description provided for @whatsAppCheckIntro.
  ///
  /// In en, this message translates to:
  /// **'Send us a WhatsApp message from {value}, so that we know the number is yours. The message is written for you: just press Send, then come back here.'**
  String whatsAppCheckIntro(String value);

  /// No description provided for @whatsAppCheckWaiting.
  ///
  /// In en, this message translates to:
  /// **'Waiting for your message...'**
  String get whatsAppCheckWaiting;

  /// No description provided for @whatsAppCheckAgain.
  ///
  /// In en, this message translates to:
  /// **'I have sent it'**
  String get whatsAppCheckAgain;

  /// No description provided for @whatsAppCheckNotYet.
  ///
  /// In en, this message translates to:
  /// **'Your message has not arrived yet. Send it from this number, without changing the text.'**
  String get whatsAppCheckNotYet;

  /// No description provided for @whatsAppCheckText.
  ///
  /// In en, this message translates to:
  /// **'I want to confirm this WhatsApp number for my TohEain account. Code: {code}'**
  String whatsAppCheckText(String code);

  /// No description provided for @contactWhatsAppHint.
  ///
  /// In en, this message translates to:
  /// **'Tenants see a WhatsApp number after you confirm it with a message to us. We cannot check other numbers yet, so tenants do not see them.'**
  String get contactWhatsAppHint;

  /// No description provided for @whatsAppAdText.
  ///
  /// In en, this message translates to:
  /// **'Hello, I saw your ad on TohEain: {title}'**
  String whatsAppAdText(String title);

  /// No description provided for @contactNone.
  ///
  /// In en, this message translates to:
  /// **'No contact details are available for this room.'**
  String get contactNone;

  /// No description provided for @contactDetailsNote.
  ///
  /// In en, this message translates to:
  /// **'Shown with the consent of the advertiser. Do not pay before you have seen the room.'**
  String get contactDetailsNote;

  /// No description provided for @contactCopy.
  ///
  /// In en, this message translates to:
  /// **'Copy'**
  String get contactCopy;

  /// No description provided for @contactCopied.
  ///
  /// In en, this message translates to:
  /// **'Copied'**
  String get contactCopied;

  /// No description provided for @contactRevealLimit.
  ///
  /// In en, this message translates to:
  /// **'You have seen the most contact details allowed today. Try again tomorrow.'**
  String get contactRevealLimit;

  /// No description provided for @shareSheetTitle.
  ///
  /// In en, this message translates to:
  /// **'Share this room'**
  String get shareSheetTitle;

  /// No description provided for @shareQrLabel.
  ///
  /// In en, this message translates to:
  /// **'QR code of the link to this room'**
  String get shareQrLabel;

  /// No description provided for @shareQrHint.
  ///
  /// In en, this message translates to:
  /// **'Someone nearby can scan this to open the room.'**
  String get shareQrHint;

  /// No description provided for @shareSheetLink.
  ///
  /// In en, this message translates to:
  /// **'Share link'**
  String get shareSheetLink;

  /// No description provided for @wantedMessage.
  ///
  /// In en, this message translates to:
  /// **'Message'**
  String get wantedMessage;

  /// No description provided for @wantedContactNote.
  ///
  /// In en, this message translates to:
  /// **'Your name and contact details are never shown on a request. Members can message you in the app.'**
  String get wantedContactNote;

  /// No description provided for @notificationMessages.
  ///
  /// In en, this message translates to:
  /// **'New messages'**
  String get notificationMessages;

  /// No description provided for @notificationMessageText.
  ///
  /// In en, this message translates to:
  /// **'Show message text'**
  String get notificationMessageText;

  /// No description provided for @notificationMessageTextHint.
  ///
  /// In en, this message translates to:
  /// **'Turn this off if other people can see your phone.'**
  String get notificationMessageTextHint;

  /// No description provided for @messagesErrorTooLong.
  ///
  /// In en, this message translates to:
  /// **'The message is too long. Shorten it and try again.'**
  String get messagesErrorTooLong;

  /// No description provided for @reportAction.
  ///
  /// In en, this message translates to:
  /// **'Report this ad'**
  String get reportAction;

  /// No description provided for @reportTitle.
  ///
  /// In en, this message translates to:
  /// **'Why are you reporting this ad?'**
  String get reportTitle;

  /// No description provided for @reportReasonScam.
  ///
  /// In en, this message translates to:
  /// **'Scam or fraud'**
  String get reportReasonScam;

  /// No description provided for @reportReasonDanger.
  ///
  /// In en, this message translates to:
  /// **'Danger or threat'**
  String get reportReasonDanger;

  /// No description provided for @reportReasonWrongInformation.
  ///
  /// In en, this message translates to:
  /// **'Wrong information'**
  String get reportReasonWrongInformation;

  /// No description provided for @reportReasonAlreadyRented.
  ///
  /// In en, this message translates to:
  /// **'Already rented'**
  String get reportReasonAlreadyRented;

  /// No description provided for @reportReasonOffensive.
  ///
  /// In en, this message translates to:
  /// **'Offensive'**
  String get reportReasonOffensive;

  /// No description provided for @reportReasonDiscriminatory.
  ///
  /// In en, this message translates to:
  /// **'Discriminatory'**
  String get reportReasonDiscriminatory;

  /// No description provided for @reportReasonOther.
  ///
  /// In en, this message translates to:
  /// **'Something else'**
  String get reportReasonOther;

  /// No description provided for @reportDetailsLabel.
  ///
  /// In en, this message translates to:
  /// **'Details (optional)'**
  String get reportDetailsLabel;

  /// No description provided for @reportDetailsHint.
  ///
  /// In en, this message translates to:
  /// **'Tell us what is wrong. Do not include phone numbers or other personal details.'**
  String get reportDetailsHint;

  /// No description provided for @reportSubmit.
  ///
  /// In en, this message translates to:
  /// **'Send report'**
  String get reportSubmit;

  /// No description provided for @reportSent.
  ///
  /// In en, this message translates to:
  /// **'Thank you. Our team will review this ad.'**
  String get reportSent;

  /// No description provided for @reportSignIn.
  ///
  /// In en, this message translates to:
  /// **'Sign in to report an ad.'**
  String get reportSignIn;

  /// No description provided for @reportErrorUnverified.
  ///
  /// In en, this message translates to:
  /// **'Verify your email address before reporting an ad.'**
  String get reportErrorUnverified;

  /// No description provided for @reportErrorOwnContent.
  ///
  /// In en, this message translates to:
  /// **'You cannot report your own ad.'**
  String get reportErrorOwnContent;

  /// No description provided for @reportErrorRestricted.
  ///
  /// In en, this message translates to:
  /// **'Your account cannot send reports right now.'**
  String get reportErrorRestricted;

  /// No description provided for @reportErrorNotFound.
  ///
  /// In en, this message translates to:
  /// **'This ad is no longer shown. You can report it only if you wrote about it in the app or opened its contact details.'**
  String get reportErrorNotFound;

  /// No description provided for @reportErrorDailyLimit.
  ///
  /// In en, this message translates to:
  /// **'You have sent the most reports allowed today. Try again tomorrow.'**
  String get reportErrorDailyLimit;

  /// No description provided for @reportErrorTooFast.
  ///
  /// In en, this message translates to:
  /// **'Too many attempts in a short time. Wait a moment, then try again.'**
  String get reportErrorTooFast;

  /// No description provided for @reportErrorTooLong.
  ///
  /// In en, this message translates to:
  /// **'The details are too long. Shorten them and try again.'**
  String get reportErrorTooLong;

  /// No description provided for @reportErrorCharacters.
  ///
  /// In en, this message translates to:
  /// **'The details have characters that cannot be sent.'**
  String get reportErrorCharacters;

  /// No description provided for @reportErrorFailed.
  ///
  /// In en, this message translates to:
  /// **'We could not send your report. Try again in a moment.'**
  String get reportErrorFailed;

  /// No description provided for @inboxModerationListingRemovedTitle.
  ///
  /// In en, this message translates to:
  /// **'Your listing was removed'**
  String get inboxModerationListingRemovedTitle;

  /// No description provided for @inboxModerationListingRejectedTitle.
  ///
  /// In en, this message translates to:
  /// **'Your listing was not approved'**
  String get inboxModerationListingRejectedTitle;

  /// No description provided for @inboxModerationRequestRemovedTitle.
  ///
  /// In en, this message translates to:
  /// **'Your room request was removed'**
  String get inboxModerationRequestRemovedTitle;

  /// No description provided for @inboxModerationRequestRejectedTitle.
  ///
  /// In en, this message translates to:
  /// **'Your room request was not approved'**
  String get inboxModerationRequestRejectedTitle;

  /// No description provided for @inboxModerationRejectedMessage.
  ///
  /// In en, this message translates to:
  /// **'Reason: {reason}. Edit it and submit again.'**
  String inboxModerationRejectedMessage(String reason);

  /// No description provided for @inboxModerationRemovedMessage.
  ///
  /// In en, this message translates to:
  /// **'Reason: {reason}.'**
  String inboxModerationRemovedMessage(String reason);

  /// No description provided for @moderationReasonMisleading.
  ///
  /// In en, this message translates to:
  /// **'misleading information'**
  String get moderationReasonMisleading;

  /// No description provided for @moderationReasonProhibited.
  ///
  /// In en, this message translates to:
  /// **'content that is not allowed'**
  String get moderationReasonProhibited;

  /// No description provided for @moderationReasonDuplicate.
  ///
  /// In en, this message translates to:
  /// **'duplicate ad'**
  String get moderationReasonDuplicate;

  /// No description provided for @moderationReasonDiscriminatory.
  ///
  /// In en, this message translates to:
  /// **'discriminatory content'**
  String get moderationReasonDiscriminatory;

  /// No description provided for @moderationReasonScam.
  ///
  /// In en, this message translates to:
  /// **'suspected scam'**
  String get moderationReasonScam;

  /// No description provided for @moderationReasonPoorQuality.
  ///
  /// In en, this message translates to:
  /// **'poor quality'**
  String get moderationReasonPoorQuality;

  /// No description provided for @moderationReasonAlreadyRented.
  ///
  /// In en, this message translates to:
  /// **'already rented'**
  String get moderationReasonAlreadyRented;

  /// No description provided for @moderationReasonOther.
  ///
  /// In en, this message translates to:
  /// **'other'**
  String get moderationReasonOther;

  /// No description provided for @reportDetailsRemaining.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =1{1 character left} other{{count} characters left}}'**
  String reportDetailsRemaining(int count);

  /// No description provided for @helpTitle.
  ///
  /// In en, this message translates to:
  /// **'Help and safety'**
  String get helpTitle;

  /// No description provided for @privacyNoticeTitle.
  ///
  /// In en, this message translates to:
  /// **'Privacy notice'**
  String get privacyNoticeTitle;

  /// No description provided for @privacyNoticeSubtitle.
  ///
  /// In en, this message translates to:
  /// **'Opens our website in the browser'**
  String get privacyNoticeSubtitle;

  /// No description provided for @termsTitle.
  ///
  /// In en, this message translates to:
  /// **'Terms of use'**
  String get termsTitle;

  /// No description provided for @termsIntro.
  ///
  /// In en, this message translates to:
  /// **'Before you post or write for the first time, please read and accept our terms of use. In short:'**
  String get termsIntro;

  /// No description provided for @termsPointTrue.
  ///
  /// In en, this message translates to:
  /// **'Post only real rooms and requests, with true details and your own photos.'**
  String get termsPointTrue;

  /// No description provided for @termsPointBanned.
  ///
  /// In en, this message translates to:
  /// **'Not allowed: fraud, sexual content, violence or threats, hate, harassment, discrimination, anything illegal, and spam.'**
  String get termsPointBanned;

  /// No description provided for @termsPointPeople.
  ///
  /// In en, this message translates to:
  /// **'Share other people\'s private details or photos only with their permission.'**
  String get termsPointPeople;

  /// No description provided for @termsPointAction.
  ///
  /// In en, this message translates to:
  /// **'You can report content and block people. We remove what breaks the rules and can suspend accounts.'**
  String get termsPointAction;

  /// No description provided for @termsPointSafe.
  ///
  /// In en, this message translates to:
  /// **'TohEain is not a party to your rental agreement. See the room before you pay.'**
  String get termsPointSafe;

  /// No description provided for @termsReadAll.
  ///
  /// In en, this message translates to:
  /// **'Read the full terms'**
  String get termsReadAll;

  /// No description provided for @termsAgree.
  ///
  /// In en, this message translates to:
  /// **'I am 18 or over and I accept the terms of use'**
  String get termsAgree;

  /// No description provided for @termsAccept.
  ///
  /// In en, this message translates to:
  /// **'Accept'**
  String get termsAccept;

  /// No description provided for @termsNotNow.
  ///
  /// In en, this message translates to:
  /// **'Not now'**
  String get termsNotNow;

  /// No description provided for @termsAccepted.
  ///
  /// In en, this message translates to:
  /// **'You have accepted the terms of use.'**
  String get termsAccepted;

  /// No description provided for @termsContinue.
  ///
  /// In en, this message translates to:
  /// **'Continue'**
  String get termsContinue;

  /// No description provided for @termsRequiredMessage.
  ///
  /// In en, this message translates to:
  /// **'Accept the terms of use first. Try again to see them.'**
  String get termsRequiredMessage;

  /// No description provided for @accountDataTitle.
  ///
  /// In en, this message translates to:
  /// **'Your data'**
  String get accountDataTitle;

  /// No description provided for @accountDataSubtitle.
  ///
  /// In en, this message translates to:
  /// **'Download a copy or delete your account'**
  String get accountDataSubtitle;

  /// No description provided for @exportTitle.
  ///
  /// In en, this message translates to:
  /// **'Download your data'**
  String get exportTitle;

  /// No description provided for @exportMessage.
  ///
  /// In en, this message translates to:
  /// **'You get one ZIP file with your profile, contacts, ads, room requests, saved items, settings, the messages you sent, and the photos of your ads. Ads you deleted are not included.'**
  String get exportMessage;

  /// No description provided for @exportPrivate.
  ///
  /// In en, this message translates to:
  /// **'We ask you to sign in again first. The file contains private information: save it somewhere safe.'**
  String get exportPrivate;

  /// No description provided for @exportButton.
  ///
  /// In en, this message translates to:
  /// **'Download my data'**
  String get exportButton;

  /// No description provided for @exportWorking.
  ///
  /// In en, this message translates to:
  /// **'Preparing your file...'**
  String get exportWorking;

  /// No description provided for @deleteAccountTitle.
  ///
  /// In en, this message translates to:
  /// **'Delete your account'**
  String get deleteAccountTitle;

  /// No description provided for @deleteAccountErased.
  ///
  /// In en, this message translates to:
  /// **'Your ads are hidden and your room requests are closed at once. Later your account is erased for good: profile, contacts, ads, photos, room requests, saved items and conversations.'**
  String get deleteAccountErased;

  /// No description provided for @deleteAccountGrace.
  ///
  /// In en, this message translates to:
  /// **'{days, plural, =0{The account is erased shortly after you ask.} =1{You have 1 day to change your mind.} other{You have {days} days to change your mind.}}'**
  String deleteAccountGrace(int days);

  /// No description provided for @deleteAccountKept.
  ///
  /// In en, this message translates to:
  /// **'What we keep: ads and messages that someone reported, and reports you sent, while they are needed; a record of the deletion and of account actions; and, if the account was suspended, the record of it and a scrambled code of the e-mail address.'**
  String get deleteAccountKept;

  /// No description provided for @deleteAccountDelay.
  ///
  /// In en, this message translates to:
  /// **'It can take longer in some cases, but at most {days} days after your request. We send you an e-mail when it is done.'**
  String deleteAccountDelay(int days);

  /// No description provided for @deleteAccountButton.
  ///
  /// In en, this message translates to:
  /// **'Delete account'**
  String get deleteAccountButton;

  /// No description provided for @deleteAccountConfirmTitle.
  ///
  /// In en, this message translates to:
  /// **'Delete your account?'**
  String get deleteAccountConfirmTitle;

  /// No description provided for @deleteAccountConfirmMessage.
  ///
  /// In en, this message translates to:
  /// **'{days, plural, =0{Your account and data are erased. This cannot be undone. You sign in once more to confirm.} =1{Your ads are hidden and your room requests are closed now. After 1 day your account and data are erased and cannot be restored. You sign in once more to confirm.} other{Your ads are hidden and your room requests are closed now. After {days} days your account and data are erased and cannot be restored. You sign in once more to confirm.}}'**
  String deleteAccountConfirmMessage(int days);

  /// No description provided for @deleteAccountPendingTitle.
  ///
  /// In en, this message translates to:
  /// **'Your account will be deleted'**
  String get deleteAccountPendingTitle;

  /// No description provided for @deleteAccountPendingMessage.
  ///
  /// In en, this message translates to:
  /// **'Deletion is planned for {date} and is finished by {latest} at the latest. Your ads are hidden and your room requests are closed. You can keep your account until the deletion starts. We send you an e-mail when it is done.'**
  String deleteAccountPendingMessage(String date, String latest);

  /// No description provided for @deleteAccountCancel.
  ///
  /// In en, this message translates to:
  /// **'Keep my account'**
  String get deleteAccountCancel;

  /// No description provided for @deleteAccountCancelled.
  ///
  /// In en, this message translates to:
  /// **'Your account stays. Show your hidden ads again under My ads. Closed room requests must be posted again.'**
  String get deleteAccountCancelled;

  /// No description provided for @deleteAccountInProgress.
  ///
  /// In en, this message translates to:
  /// **'The deletion has already started and cannot be stopped.'**
  String get deleteAccountInProgress;

  /// No description provided for @identityOtherAccount.
  ///
  /// In en, this message translates to:
  /// **'You signed in to a different account. Nothing was changed.'**
  String get identityOtherAccount;

  /// No description provided for @identityExpired.
  ///
  /// In en, this message translates to:
  /// **'Please sign in again to confirm it is you.'**
  String get identityExpired;

  /// No description provided for @historyRestored.
  ///
  /// In en, this message translates to:
  /// **'Given back after another review'**
  String get historyRestored;

  /// No description provided for @inboxModerationListingRestoredTitle.
  ///
  /// In en, this message translates to:
  /// **'Your listing was given back'**
  String get inboxModerationListingRestoredTitle;

  /// No description provided for @inboxModerationListingDeclinedTitle.
  ///
  /// In en, this message translates to:
  /// **'Your listing stays removed'**
  String get inboxModerationListingDeclinedTitle;

  /// No description provided for @inboxModerationRequestRestoredTitle.
  ///
  /// In en, this message translates to:
  /// **'Your room request was given back'**
  String get inboxModerationRequestRestoredTitle;

  /// No description provided for @inboxModerationRequestDeclinedTitle.
  ///
  /// In en, this message translates to:
  /// **'Your room request stays removed'**
  String get inboxModerationRequestDeclinedTitle;

  /// No description provided for @inboxModerationRestoredMessage.
  ///
  /// In en, this message translates to:
  /// **'We looked again and gave it back. It is still hidden; open it to show it again.'**
  String get inboxModerationRestoredMessage;

  /// No description provided for @appealRemoved.
  ///
  /// In en, this message translates to:
  /// **'A moderator removed this ad on {date}. Reason: {reason}.'**
  String appealRemoved(String date, String reason);

  /// No description provided for @appealOffer.
  ///
  /// In en, this message translates to:
  /// **'If you think this is wrong, ask for another review until {date}. Someone else will look at it. You can ask once.'**
  String appealOffer(String date);

  /// No description provided for @appealAction.
  ///
  /// In en, this message translates to:
  /// **'Ask for another review'**
  String get appealAction;

  /// No description provided for @appealHint.
  ///
  /// In en, this message translates to:
  /// **'Say why the ad should come back. Do not include phone numbers or other personal details.'**
  String get appealHint;

  /// No description provided for @appealLabel.
  ///
  /// In en, this message translates to:
  /// **'Your explanation'**
  String get appealLabel;

  /// No description provided for @appealSubmit.
  ///
  /// In en, this message translates to:
  /// **'Send'**
  String get appealSubmit;

  /// No description provided for @appealSent.
  ///
  /// In en, this message translates to:
  /// **'Sent. We will tell you the result in your notifications.'**
  String get appealSent;

  /// No description provided for @appealOpen.
  ///
  /// In en, this message translates to:
  /// **'You asked for another review on {date}. We will tell you the result in your notifications.'**
  String appealOpen(String date);

  /// No description provided for @appealDeclined.
  ///
  /// In en, this message translates to:
  /// **'Someone else looked again. The ad stays removed. This decision is final.'**
  String get appealDeclined;

  /// No description provided for @appealClosed.
  ///
  /// In en, this message translates to:
  /// **'Your request is closed.'**
  String get appealClosed;

  /// No description provided for @appealTooLate.
  ///
  /// In en, this message translates to:
  /// **'The time to ask for another review is over.'**
  String get appealTooLate;

  /// No description provided for @appealErrorAlreadyMade.
  ///
  /// In en, this message translates to:
  /// **'You already asked for another review of this ad.'**
  String get appealErrorAlreadyMade;

  /// No description provided for @blockedTitle.
  ///
  /// In en, this message translates to:
  /// **'Blocked people'**
  String get blockedTitle;

  /// No description provided for @blockedSubtitle.
  ///
  /// In en, this message translates to:
  /// **'See who you blocked, or unblock them'**
  String get blockedSubtitle;

  /// No description provided for @blockedMessage.
  ///
  /// In en, this message translates to:
  /// **'You and these people cannot message each other, and you do not see their ads in search.'**
  String get blockedMessage;

  /// No description provided for @blockedEmptyTitle.
  ///
  /// In en, this message translates to:
  /// **'You have not blocked anyone'**
  String get blockedEmptyTitle;

  /// No description provided for @blockedEmptyMessage.
  ///
  /// In en, this message translates to:
  /// **'To block someone, open your conversation with them and choose Block from the menu.'**
  String get blockedEmptyMessage;

  /// No description provided for @blockedUnknown.
  ///
  /// In en, this message translates to:
  /// **'Blocked person'**
  String get blockedUnknown;

  /// No description provided for @blockedAdvertiser.
  ///
  /// In en, this message translates to:
  /// **'The person who posted this ad'**
  String get blockedAdvertiser;

  /// No description provided for @blockedWroteAboutAd.
  ///
  /// In en, this message translates to:
  /// **'A person who wrote to you about this ad'**
  String get blockedWroteAboutAd;

  /// No description provided for @blockedSeeker.
  ///
  /// In en, this message translates to:
  /// **'The person looking for a room'**
  String get blockedSeeker;

  /// No description provided for @blockedWroteAboutRequest.
  ///
  /// In en, this message translates to:
  /// **'A person who wrote to you about your request'**
  String get blockedWroteAboutRequest;

  /// No description provided for @blockedOn.
  ///
  /// In en, this message translates to:
  /// **'Blocked on {date}'**
  String blockedOn(String date);

  /// No description provided for @blockedSeeMessages.
  ///
  /// In en, this message translates to:
  /// **'See messages'**
  String get blockedSeeMessages;

  /// No description provided for @unblockButton.
  ///
  /// In en, this message translates to:
  /// **'Unblock'**
  String get unblockButton;

  /// No description provided for @unblockConfirmTitle.
  ///
  /// In en, this message translates to:
  /// **'Unblock this person?'**
  String get unblockConfirmTitle;

  /// No description provided for @unblockConfirmMessage.
  ///
  /// In en, this message translates to:
  /// **'You can message each other again, unless they blocked you too. You will also see their ads in search again.'**
  String get unblockConfirmMessage;

  /// No description provided for @unblockDone.
  ///
  /// In en, this message translates to:
  /// **'Unblocked.'**
  String get unblockDone;

  /// No description provided for @inboxModerationListingPhotoTitle.
  ///
  /// In en, this message translates to:
  /// **'A photo was removed from your listing'**
  String get inboxModerationListingPhotoTitle;

  /// No description provided for @noPhoto.
  ///
  /// In en, this message translates to:
  /// **'No photo available'**
  String get noPhoto;

  /// No description provided for @historyPhotoRemoved.
  ///
  /// In en, this message translates to:
  /// **'A moderator removed a photo'**
  String get historyPhotoRemoved;
}

class _AppLocalizationsDelegate extends LocalizationsDelegate<AppLocalizations> {
  const _AppLocalizationsDelegate();

  @override
  Future<AppLocalizations> load(Locale locale) {
    return SynchronousFuture<AppLocalizations>(lookupAppLocalizations(locale));
  }

  @override
  bool isSupported(Locale locale) => <String>['en', 'my'].contains(locale.languageCode);

  @override
  bool shouldReload(_AppLocalizationsDelegate old) => false;
}

AppLocalizations lookupAppLocalizations(Locale locale) {
  // Lookup logic when only language code is specified.
  switch (locale.languageCode) {
    case 'en':
      return AppLocalizationsEn();
    case 'my':
      return AppLocalizationsMy();
  }

  throw FlutterError(
    'AppLocalizations.delegate failed to load unsupported locale "$locale". This is likely '
    'an issue with the localizations generation tool. Please file an issue '
    'on GitHub with a reproducible sample app and the gen-l10n configuration '
    'that was used.',
  );
}
