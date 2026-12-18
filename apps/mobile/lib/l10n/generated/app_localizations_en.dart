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
}
