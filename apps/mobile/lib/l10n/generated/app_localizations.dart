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
  /// **'ShweEain'**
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
