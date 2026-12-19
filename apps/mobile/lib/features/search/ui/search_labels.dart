import '../../../core/format/formatters.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../data/search_models.dart';

/// Words for API values. Null means "not stated" (the value is `unknown`, or one this app version does not know):
/// screens show "Not stated" for it, never a guess.
abstract final class SearchLabels {
  static String? roomType(AppLocalizations l10n, String value) => switch (value) {
    'master' => l10n.roomTypeMaster,
    'common' => l10n.roomTypeCommon,
    'junior' => l10n.roomTypeJunior,
    'study' => l10n.roomTypeStudy,
    'studio' => l10n.roomTypeStudio,
    'utility' => l10n.roomTypeUtility,
    'other' => l10n.roomTypeOther,
    _ => null,
  };

  static String? arrangement(AppLocalizations l10n, String value) => switch (value) {
    'whole_room' => l10n.arrangementWholeRoom,
    'shared_room' => l10n.arrangementSharedRoom,
    'bed_space' => l10n.arrangementBedSpace,
    'entire_property' => l10n.arrangementEntireProperty,
    _ => null,
  };

  static String? propertyType(AppLocalizations l10n, String value) => switch (value) {
    'hdb' => l10n.propertyHdb,
    'condo' => l10n.propertyCondo,
    'apartment' => l10n.propertyApartment,
    'landed' => l10n.propertyLanded,
    'shophouse' => l10n.propertyShophouse,
    'other' => l10n.propertyOther,
    _ => null,
  };

  static String? flatType(AppLocalizations l10n, String value) => switch (value) {
    'one_room' => l10n.flatRooms(1),
    'two_room' => l10n.flatRooms(2),
    'three_room' => l10n.flatRooms(3),
    'four_room' => l10n.flatRooms(4),
    'five_room' => l10n.flatRooms(5),
    'executive' => l10n.flatExecutive,
    'jumbo' => l10n.flatJumbo,
    _ => null,
  };

  static String? cooking(AppLocalizations l10n, String value) => switch (value) {
    'full' => l10n.cookingFull,
    'light' => l10n.cookingLight,
    'none' => l10n.cookingNone,
    _ => null,
  };

  static String? policy(AppLocalizations l10n, String value) => switch (value) {
    'allowed' => l10n.valueAllowed,
    'restricted' => l10n.valueRestricted,
    'not_allowed' => l10n.valueNotAllowed,
    _ => null,
  };

  static String? yesNo(AppLocalizations l10n, String value) => switch (value) {
    'yes' => l10n.valueYes,
    'no' => l10n.valueNo,
    _ => null,
  };

  static String? bathroom(AppLocalizations l10n, String value) => switch (value) {
    'attached' => l10n.bathroomAttached,
    'shared' => l10n.bathroomShared,
    _ => null,
  };

  static String? furnishing(AppLocalizations l10n, String value) => switch (value) {
    'full' => l10n.furnishingFull,
    'partial' => l10n.furnishingPartial,
    'none' => l10n.furnishingNone,
    _ => null,
  };

  static String? bed(AppLocalizations l10n, String value) => switch (value) {
    'single' => l10n.bedSingle,
    'super_single' => l10n.bedSuperSingle,
    'queen' => l10n.bedQueen,
    'king' => l10n.bedKing,
    'bunk' => l10n.bedBunk,
    'none' => l10n.bedNone,
    _ => null,
  };

  static String sort(AppLocalizations l10n, String value) => switch (value) {
    'price_asc' => l10n.sortPriceAsc,
    'price_desc' => l10n.sortPriceDesc,
    'lowest_move_in' => l10n.sortLowestMoveIn,
    'nearest_mrt' => l10n.sortNearestMrt,
    'latest' => l10n.sortLatest,
    _ => l10n.sortBestMatch,
  };

  static String distance(AppLocalizations l10n, int? meters) => switch (meters) {
    null || SearchOptions.anyDistance => l10n.searchDistanceAny(Formatters.decimal(SearchOptions.anyDistance / 1000)),
    < 1000 => l10n.searchDistanceMeters(Formatters.meters(meters)),
    _ => l10n.searchDistanceKilometres(Formatters.decimal(meters / 1000)),
  };

  static String money(Money money) => Formatters.money(money.amount, currency: money.currency);

  /// Deposit: "None", the amount, or "About S$900" when it was worked out from months of rent.
  static String? deposit(AppLocalizations l10n, String status, Money? amount, {bool derived = false, num? months}) {
    if (status == 'none') {
      return l10n.valueNone;
    }

    if (status != 'required') {
      return null;
    }

    if (amount != null) {
      return derived ? l10n.depositAbout(money(amount)) : money(amount);
    }

    return switch (months) {
      null => null,
      1 => l10n.depositOneMonth,
      _ => l10n.depositMonths(Formatters.decimal(months)),
    };
  }

  /// Agent fee: "None" or the amount. "Required" without an amount stays "not stated".
  static String? agentFee(AppLocalizations l10n, String status, Money? amount) => switch (status) {
    'none' => l10n.valueNone,
    'required' when amount != null => money(amount),
    _ => null,
  };

  static String? utilities(AppLocalizations l10n, String status, Money? amount) => switch (status) {
    'included' => l10n.utilitiesIncluded,
    'separate' when amount != null => l10n.utilitiesSeparateAmount(money(amount)),
    'separate' => l10n.utilitiesSeparate,
    _ => null,
  };

  static String? lease(AppLocalizations l10n, int? min, int? max) => switch ((min, max)) {
    (null, null) => null,
    (final int min, null) => l10n.leaseMin(min),
    (null, final int max) => l10n.leaseMax(max),
    (final int min, final int max) when min == max => l10n.leaseMin(min),
    (final int min, final int max) => l10n.leaseRange(min, max),
  };

  static String advertiserType(AppLocalizations l10n, String type) => switch (type) {
    'owner' => l10n.advertiserTypeOwner,
    'authorised_tenant' => l10n.advertiserTypeTenant,
    _ => l10n.advertiserTypeAgent,
  };
}
