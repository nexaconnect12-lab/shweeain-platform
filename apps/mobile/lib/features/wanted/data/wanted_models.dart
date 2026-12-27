import 'package:flutter/foundation.dart';

import '../../../core/widgets/price_label.dart';
import '../../search/data/search_filter.dart';

/// What a Wanted ad is for (FR-WNT-01, FR-RMT-01). Mirrors Core.Api `/wanted/v1`.
enum WantedKind {
  roomWanted('room_wanted'),
  roommateWanted('roommate_wanted'),
  existingTenantSeeking('existing_tenant_seeking'),
  groupSeeking('group_seeking');

  const WantedKind(this.apiValue);

  final String apiValue;

  /// Kinds that describe what someone looks for; an existing tenant's ad describes a room through its listing.
  bool get isDemand => this != existingTenantSeeking;

  static WantedKind? fromApi(Object? value) {
    for (final kind in values) {
      if (kind.apiValue == value) {
        return kind;
      }
    }
    return null;
  }
}

/// Limits the server checks too (`Wanted` settings); the app uses them to guide input.
abstract final class WantedOptions {
  static const maxStations = 10;
  static const maxLines = 3;
  static const maxAreas = 5;
  static const maxPeople = 8;
  static const maxLifestyle = 10;
  static const maxAmenities = 10;
  static const maxDescription = 1500;
  static const maxFlexibleDays = 60;
  static const distances = [250, 500, 800, 1000, 1500, 2000];
  static const channels = ['in_app_chat', 'phone', 'whatsapp', 'telegram', 'viber'];
}

@immutable
class WantedStation {
  const WantedStation({required this.id, required this.nameEn, this.nameMy, this.lines = const []});

  factory WantedStation.fromJson(Map<String, Object?> json) {
    final name = json['name']! as Map<String, Object?>;
    return WantedStation(
      id: (json['id']! as num).toInt(),
      nameEn: name['en']! as String,
      nameMy: name['my'] as String?,
      lines: [for (final line in json['lines']! as List) line! as String],
    );
  }

  final int id;
  final String nameEn;
  final String? nameMy;
  final List<String> lines;

  String label(String language) => language == 'my' ? (nameMy ?? nameEn) : nameEn;

  @override
  bool operator ==(Object other) => other is WantedStation && other.id == id;

  @override
  int get hashCode => id.hashCode;
}

/// What a request looks for. Empty lists and nulls mean "any" (never "none").
@immutable
class WantedCriteria {
  const WantedCriteria({
    this.stations = const [],
    this.lineCodes = const [],
    this.areas = const [],
    this.maxDistanceM,
    required this.budgetMax,
    this.currency = 'SGD',
    required this.basis,
    this.maxDeposit,
    this.roomTypes = const [],
    this.arrangements = const [],
    this.propertyTypes = const [],
    this.cooking = const [],
    this.groupSize = 1,
    this.maxSharing,
    required this.moveIn,
    this.flexibleDays = 0,
    this.leaseMonths,
    this.preferredAmenities = const {},
  });

  factory WantedCriteria.fromJson(Map<String, Object?> json) {
    final budget = json['budget']! as Map<String, Object?>;
    List<String> strings(String key) => [for (final v in (json[key] as List?) ?? const []) v! as String];
    return WantedCriteria(
      stations: [for (final s in json['stations']! as List) WantedStation.fromJson(s! as Map<String, Object?>)],
      lineCodes: strings('lineCodes'),
      areas: [
        for (final a in (json['areas'] as List?) ?? const [])
          if (a case {'id': final int id, 'name': {'en': final String en, 'my': final String? my}})
            SelectedArea(id: id, nameEn: en, nameMy: my),
      ],
      maxDistanceM: (json['maxDistanceM'] as num?)?.toInt(),
      budgetMax: budget['max']! as num,
      currency: budget['currency']! as String,
      basis: PriceBasis.fromApi(budget['basis']! as String) ?? (throw const FormatException('basis')),
      maxDeposit: json['maxDeposit'] as num?,
      roomTypes: strings('roomTypes'),
      arrangements: strings('arrangements'),
      propertyTypes: strings('propertyTypes'),
      cooking: strings('cooking'),
      groupSize: (json['groupSize']! as num).toInt(),
      maxSharing: (json['maxSharing'] as num?)?.toInt(),
      moveIn: DateTime.parse(json['moveIn']! as String),
      flexibleDays: (json['flexibleDays']! as num).toInt(),
      leaseMonths: (json['leaseMonths'] as num?)?.toInt(),
      preferredAmenities: {for (final id in (json['preferredAmenityIds'] as List?) ?? const []) (id! as num).toInt()},
    );
  }

  final List<WantedStation> stations;
  final List<String> lineCodes;

  /// Regions and towns; a room near a station or in an area fits.
  final List<SelectedArea> areas;
  final int? maxDistanceM;
  final num budgetMax;
  final String currency;
  final PriceBasis basis;
  final num? maxDeposit;
  final List<String> roomTypes;
  final List<String> arrangements;
  final List<String> propertyTypes;
  final List<String> cooking;
  final int groupSize;
  final int? maxSharing;
  final DateTime moveIn;
  final int flexibleDays;
  final int? leaseMonths;

  /// Amenities the person would like. A wish: shown to owners, never a reason to leave a room out.
  final Set<int> preferredAmenities;

  bool get hasStations => stations.isNotEmpty || lineCodes.isNotEmpty;

  Map<String, Object?> toJson() => {
    'stationIds': [for (final s in stations) s.id],
    'lineCodes': lineCodes,
    if (hasStations && maxDistanceM != null) 'maxDistanceM': maxDistanceM,
    'areaIds': [for (final a in areas) a.id]..sort(),
    'budget': {'max': budgetMax, 'basis': basis.apiValue},
    if (maxDeposit != null) 'maxDeposit': maxDeposit,
    'roomTypes': roomTypes,
    'arrangements': arrangements,
    'propertyTypes': propertyTypes,
    'cooking': cooking,
    'groupSize': groupSize,
    if (maxSharing != null) 'maxSharing': maxSharing,
    'moveIn': apiDate(moveIn),
    'flexibleDays': flexibleDays,
    if (leaseMonths != null) 'leaseMonths': leaseMonths,
    'preferredAmenityIds': [...preferredAmenities]..sort(),
  };

  /// The request as a search (Find rooms): stations, areas, budget, deposit, room facts and move-in. The search filter has
  /// no lease and takes whole currency units, so the results can be slightly wider. Preferred
  /// amenities are left out: as a filter they would hide rooms that do not state them.
  SearchFilter toSearchFilter() => SearchFilter(
    stations: {for (final s in stations) SelectedStation(id: s.id, nameEn: s.nameEn, nameMy: s.nameMy)},
    lines: {...lineCodes},
    maxDistanceM: hasStations ? maxDistanceM : null,
    areas: {...areas},
    priceBasis: basis,
    priceMax: budgetMax.floor(),
    maxDeposit: maxDeposit?.floor(),
    roomTypes: {...roomTypes},
    arrangements: {...arrangements},
    propertyTypes: {...propertyTypes},
    cooking: {...cooking},
    groupSize: groupSize > 1 ? groupSize : null,
    maxSharing: maxSharing,
    moveIn: moveIn.add(Duration(days: flexibleDays)),
  );
}

String apiDate(DateTime date) =>
    '${date.year.toString().padLeft(4, '0')}-${date.month.toString().padLeft(2, '0')}-${date.day.toString().padLeft(2, '0')}';

final _uuidPattern = RegExp(r'^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$');

/// A linked listing ID from the server, used in a route: anything but a UUID is dropped.
String? _listingId(Object? value) => value is String && _uuidPattern.hasMatch(value) ? value : null;

/// An ad as other signed-in users see it: no name, ID or contact value of the person who posted it.
@immutable
class WantedAd {
  const WantedAd({
    required this.id,
    required this.kind,
    this.criteria,
    this.linkedListingId,
    this.aboutMe = const [],
    this.lookingFor = const [],
    this.descriptionMy,
    this.descriptionEn,
    this.contactChannels = const [],
    this.postedAt,
    this.mine = false,
  });

  factory WantedAd.fromJson(Map<String, Object?> json) {
    final lifestyle = json['lifestyle']! as Map<String, Object?>;
    final description = json['description']! as Map<String, Object?>;
    final criteria = json['criteria'];
    return WantedAd(
      id: json['id']! as String,
      kind: WantedKind.fromApi(json['kind']) ?? (throw const FormatException('kind')),
      criteria: criteria == null ? null : WantedCriteria.fromJson(criteria as Map<String, Object?>),
      linkedListingId: _listingId(json['linkedListingId']),
      aboutMe: [for (final k in lifestyle['aboutMe']! as List) k! as String],
      lookingFor: [for (final k in lifestyle['lookingFor']! as List) k! as String],
      descriptionMy: description['my'] as String?,
      descriptionEn: description['en'] as String?,
      contactChannels: [for (final c in json['contactChannels']! as List) c! as String],
      postedAt: switch (json['postedAt']) {
        final String at => DateTime.parse(at),
        _ => null,
      },
      mine: json['mine'] as bool? ?? false,
    );
  }

  final String id;
  final WantedKind kind;
  final WantedCriteria? criteria;
  final String? linkedListingId;
  final List<String> aboutMe;
  final List<String> lookingFor;
  final String? descriptionMy;
  final String? descriptionEn;
  final List<String> contactChannels;
  final DateTime? postedAt;
  final bool mine;

  String description(String language) =>
      (language == 'my' ? (descriptionMy ?? descriptionEn) : (descriptionEn ?? descriptionMy)) ?? '';
}

/// An ad as its owner sees it in My requests.
@immutable
class MyWantedAd {
  const MyWantedAd({
    required this.ad,
    required this.state,
    required this.version,
    this.reviewReasons = const [],
    this.commands = const [],
    this.expiresAt,
    this.repostAvailableAt,
    this.removedAt,
    this.repostCount = 0,
  });

  factory MyWantedAd.fromJson(Map<String, Object?> json) => MyWantedAd(
    ad: WantedAd.fromJson(json['ad']! as Map<String, Object?>),
    state: json['state']! as String,
    version: (json['version']! as num).toInt(),
    reviewReasons: [for (final r in json['reviewReasons']! as List) r! as String],
    commands: [for (final c in json['commands']! as List) c! as String],
    expiresAt: switch (json['expiresAt']) {
      final String at => DateTime.parse(at),
      _ => null,
    },
    repostAvailableAt: switch (json['repostAvailableAt']) {
      final String at => DateTime.parse(at),
      _ => null,
    },
    removedAt: switch (json['removedAt']) {
      final String at => DateTime.parse(at),
      _ => null,
    },
    repostCount: (json['repostCount'] as num?)?.toInt() ?? 0,
  );

  final WantedAd ad;
  final String state;
  final int version;
  final List<String> reviewReasons;
  final List<String> commands;
  final DateTime? expiresAt;
  final DateTime? repostAvailableAt;

  /// When a moderator removed it (ADR-0025); null when not removed.
  final DateTime? removedAt;
  final int repostCount;

  bool allows(String command) => commands.contains(command);
}

/// A new or changed ad, as the form sends it.
@immutable
class WantedInput {
  const WantedInput({
    required this.kind,
    this.criteria,
    this.linkedListingId,
    this.aboutMe = const [],
    this.lookingFor = const [],
    this.descriptionMy,
    this.descriptionEn,
    this.contactChannels = const ['in_app_chat'],
  });

  factory WantedInput.from(WantedAd ad) => WantedInput(
    kind: ad.kind,
    criteria: ad.criteria,
    linkedListingId: ad.linkedListingId,
    aboutMe: ad.aboutMe,
    lookingFor: ad.lookingFor,
    descriptionMy: ad.descriptionMy,
    descriptionEn: ad.descriptionEn,
    contactChannels: ad.contactChannels,
  );

  final WantedKind kind;
  final WantedCriteria? criteria;
  final String? linkedListingId;
  final List<String> aboutMe;
  final List<String> lookingFor;
  final String? descriptionMy;
  final String? descriptionEn;
  final List<String> contactChannels;

  Map<String, Object?> toJson() => {
    'kind': kind.apiValue,
    if (kind.isDemand && criteria != null) 'criteria': criteria!.toJson(),
    if (!kind.isDemand) 'linkedListingId': linkedListingId,
    'lifestyle': {'aboutMe': aboutMe, 'lookingFor': lookingFor},
    'description': {
      if (descriptionMy?.trim().isNotEmpty ?? false) 'my': descriptionMy!.trim(),
      if (descriptionEn?.trim().isNotEmpty ?? false) 'en': descriptionEn!.trim(),
    },
    'contactChannels': contactChannels,
  };
}

@immutable
class LifestyleOption {
  const LifestyleOption({required this.key, required this.nameEn, this.nameMy, this.active = true});

  factory LifestyleOption.fromJson(Map<String, Object?> json) {
    final name = json['name']! as Map<String, Object?>;
    return LifestyleOption(
      key: json['key']! as String,
      nameEn: name['en']! as String,
      nameMy: name['my'] as String?,
      active: json['active'] as bool? ?? true,
    );
  }

  final String key;

  /// Retired items are still named on ads that carry them but are no longer offered.
  final bool active;
  final String nameEn;

  /// Empty until a native speaker reviews the names (D-20); the English name is shown instead.
  final String? nameMy;

  String label(String language) => language == 'my' ? (nameMy ?? nameEn) : nameEn;
}

@immutable
class WantedPage {
  const WantedPage({required this.items, this.nextCursor});

  final List<WantedAd> items;
  final String? nextCursor;
}

/// Commands the owner may send (the server lists those allowed now).
enum WantedCommand {
  pause('pause', 'pause'),
  resume('resume', 'resume'),
  markFound('mark_found', 'mark-found'),
  archive('archive', 'archive'),
  resubmit('resubmit', 'resubmit');

  const WantedCommand(this.apiValue, this.path);

  final String apiValue;
  final String path;
}
