import '../../../core/format/formatters.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../data/search_filter.dart';
import '../data/search_repository.dart';
import '../data/search_models.dart';

/// Words for API values. Null means "not stated" (the value is `unknown`, or one this app version does not know):
/// screens show "Not stated" for it, never a guess.
abstract final class SearchLabels {
  /// Where a search looks: its first places by name, and how many more. [areas] gives names a saved search lacks.
  static String place(AppLocalizations l10n, SearchFilter filter, String language, List<AreaOption>? areas) {
    final names = [
      if (filter.near case final point?) l10n.postalNear(point.code),
      for (final line in filter.lines.toList()..sort()) l10n.stationLineLabel(line),
      for (final station in filter.stations) station.label(language),
      for (final area in filter.areas)
        area.hasName
            ? area.label(language)
            : areas?.where((a) => a.id == area.id).firstOrNull?.label(language) ?? area.label(language),
    ];
    const shown = 3;
    final separator = language == 'my' ? '\u104A ' : ', ';
    return names.isEmpty
        ? l10n.placeAnywhere
        : [names.take(shown).join(separator), if (names.length > shown) '+${names.length - shown}'].join(' ');
  }

  /// What the price covers and its limits, such as "per person up to S$500". Null without a price filter.
  static String? price(AppLocalizations l10n, SearchFilter filter) {
    final basis = filter.priceBasis;
    if (basis == null) {
      return null;
    }

    String money(int amount) => Formatters.money(amount, currency: searchCurrency);
    return [
      basis.label(l10n),
      switch ((filter.priceMin, filter.priceMax)) {
        (final min?, final max?) => '${money(min)} - ${money(max)}',
        (final min?, null) => l10n.priceFrom(money(min)),
        (null, final max?) => l10n.priceUpTo(money(max)),
        _ => null,
      },
    ].nonNulls.join(' ');
  }

  /// The main filters of a search in words; those not named here are at least counted. Null without filters.
  static String? filters(AppLocalizations l10n, SearchFilter filter, String language) {
    final count = filter.activeFilterCount;
    if (count == 0) {
      return null;
    }

    final named = [
      if (filter.keywords case final words?) quoted(words),
      ?price(l10n, filter),
      if (filter.roomTypes.isNotEmpty) [for (final v in filter.roomTypes) ?roomType(l10n, v)].join(' / '),
      if (filter.arrangements.isNotEmpty) [for (final v in filter.arrangements) ?arrangement(l10n, v)].join(' / '),
    ];
    return [
      ...named,
      if (named.length < count) l10n.searchFiltersActive(count),
    ].join(language == 'my' ? '\u104A ' : ', ');
  }

  /// Search words as they were typed, told apart from the filters.
  static String quoted(String words) => '\u201C$words\u201D';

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

  /// Whom a room is for; null when the ad does not say.
  static String? gender(AppLocalizations l10n, String value) => switch (value) {
    'male' => l10n.genderMale,
    'female' => l10n.genderFemale,
    'both' => l10n.genderBoth,
    _ => null,
  };

  /// Said on a room's card only when it is not open to everybody.
  static String? genderOnly(AppLocalizations l10n, String value) => switch (value) {
    'male' => l10n.genderMaleOnly,
    'female' => l10n.genderFemaleOnly,
    _ => null,
  };

  /// Null when the ad does not say, as for [aircon] and [floor].
  static String? couples(AppLocalizations l10n, String value) => switch (value) {
    'yes' => l10n.couplesWelcome,
    'no' => l10n.couplesNot,
    _ => null,
  };

  static String? aircon(AppLocalizations l10n, String value) => switch (value) {
    'any_time' => l10n.airconAnyTime,
    'limited_hours' => l10n.airconLimitedHours,
    _ => null,
  };

  static String? floor(AppLocalizations l10n, String value) => switch (value) {
    'low' => l10n.floorLow,
    'middle' => l10n.floorMiddle,
    'high' => l10n.floorHigh,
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
    'nearest_point' => l10n.sortNearestPoint,
    'latest' => l10n.sortLatest,
    _ => l10n.sortBestMatch,
  };

  static String distance(AppLocalizations l10n, int? meters) => switch (meters) {
    null || SearchOptions.anyDistance => l10n.searchDistanceAny(Formatters.decimal(SearchOptions.anyDistance / 1000)),
    < 1000 => l10n.searchDistanceMeters(Formatters.meters(meters)),
    _ => l10n.searchDistanceKilometres(Formatters.decimal(meters / 1000)),
  };

  /// How far a room is from the searched postal code.
  static String fromPostalCode(AppLocalizations l10n, int meters, String code) => meters < 1000
      ? l10n.postalDistanceMeters(Formatters.meters(meters), code)
      : l10n.postalDistanceKilometres(Formatters.kilometres(meters), code);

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
