import '../../post/data/post_models.dart';

/// One of the advertiser's listings in My Ads (Core.Api `/listings/v1/my-listings`, Phase 14).
class MyListing {
  const MyListing({
    required this.id,
    required this.version,
    required this.state,
    this.titleMy,
    this.titleEn,
    this.coverPhotoId,
    required this.priceAmount,
    required this.currency,
    required this.priceBasis,
    required this.availableFrom,
    this.publishedAt,
    this.expiresAt,
    required this.expiresSoon,
    this.repostedAt,
    required this.repostCount,
    this.repostAvailableAt,
    this.availabilityConfirmedAt,
    required this.reviewReasons,
    required this.commands,
    required this.views30Days,
    required this.updatedAt,
    this.number,
    this.answerBy,
    this.pausedWithoutAnswer = false,
  });

  factory MyListing.fromJson(Map<String, Object?> json) {
    DateTime? time(String key) => json[key] is String ? DateTime.parse(json[key]! as String) : null;
    final price = json['price']! as Map<String, Object?>;
    final cover = json['cover'] as Map<String, Object?>?;
    return MyListing(
      id: json['id']! as String,
      version: (json['version']! as num).toInt(),
      state: json['state']! as String,
      titleMy: json['titleMy'] as String?,
      titleEn: json['titleEn'] as String?,
      coverPhotoId: cover?['id'] as String?,
      priceAmount: price['amount']! as num,
      currency: price['currency']! as String,
      priceBasis: price['basis']! as String,
      availableFrom: DateTime.parse(json['availableFrom']! as String),
      publishedAt: time('publishedAt'),
      expiresAt: time('expiresAt'),
      expiresSoon: json['expiresSoon']! as bool,
      repostedAt: time('repostedAt'),
      repostCount: (json['repostCount']! as num).toInt(),
      repostAvailableAt: time('repostAvailableAt'),
      availabilityConfirmedAt: time('availabilityConfirmedAt'),
      reviewReasons: [for (final r in json['reviewReasons']! as List) r as String],
      commands: {for (final c in json['commands']! as List) c as String},
      views30Days: (json['views30Days']! as num).toInt(),
      updatedAt: DateTime.parse(json['updatedAt']! as String),
      number: json['number'] is int ? json['number']! as int : null,
      answerBy: time('answerBy'),
      pausedWithoutAnswer: json['pausedWithoutAnswer'] == true,
    );
  }

  final String id;
  final int version;

  /// `active`, `pending_review`, `paused`, `rented`, `expired`, `archived`, `rejected` or `removed`.
  final String state;
  final String? titleMy;
  final String? titleEn;
  final String? coverPhotoId;
  final num priceAmount;
  final String currency;
  final String priceBasis;
  final DateTime availableFrom;
  final DateTime? publishedAt;
  final DateTime? expiresAt;

  /// Within the reminder window before expiry (FR-LST-07).
  final bool expiresSoon;
  final DateTime? repostedAt;
  final int repostCount;

  /// When a repost is possible (now or later); null when the state does not allow one.
  final DateTime? repostAvailableAt;
  final DateTime? availabilityConfirmedAt;

  /// Why it waits for review or was not approved; empty otherwise.
  final List<String> reviewReasons;

  /// What the advertiser may do now: `edit`, `pause`, `resume`, `mark_rented`, `confirm_availability`, `repost`,
  /// `archive`, `delete`, `resubmit`.
  final Set<String> commands;
  final int views30Days;
  final DateTime updatedAt;

  /// The number people name the ad by, for example to support.
  final int? number;

  /// Until when the advertiser should say whether the room is still available; null when they are not asked now.
  final DateTime? answerBy;

  /// Paused because that question was not answered. "Still available" shows the ad again.
  final bool pausedWithoutAnswer;

  /// Whether the question is open.
  bool get asked => answerBy != null || pausedWithoutAnswer;

  bool can(String command) => commands.contains(command);

  bool get live => state == 'active';

  String? title(String localeName) => localeName == 'my' ? titleMy ?? titleEn : titleEn ?? titleMy;
}

/// A listing with its wizard document, for editing.
class MyListingDetail {
  const MyListingDetail({required this.listing, required this.data});

  factory MyListingDetail.fromJson(Map<String, Object?> json) => MyListingDetail(
    listing: MyListing.fromJson(json['listing']! as Map<String, Object?>),
    data: DraftData(json['data']! as Map<String, Object?>),
  );

  final MyListing listing;
  final DraftData data;
}

/// The answer to an edit: the listing now, and whether a moderator checks it first (and why).
class MyListingEdit {
  const MyListingEdit({required this.detail, required this.heldForReview, required this.reviewReasons});

  factory MyListingEdit.fromJson(Map<String, Object?> json) => MyListingEdit(
    detail: MyListingDetail.fromJson(json['listing']! as Map<String, Object?>),
    heldForReview: json['heldForReview']! as bool,
    reviewReasons: [for (final r in json['reviewReasons']! as List) r as String],
  );

  final MyListingDetail detail;
  final bool heldForReview;
  final List<String> reviewReasons;
}

class ListingHistoryItem {
  const ListingHistoryItem({
    required this.at,
    required this.action,
    required this.stateAfter,
    required this.changes,
    this.priceAmount,
  });

  factory ListingHistoryItem.fromJson(Map<String, Object?> json) => ListingHistoryItem(
    at: DateTime.parse(json['at']! as String),
    action: json['action']! as String,
    stateAfter: json['stateAfter']! as String,
    changes: [for (final c in json['changes']! as List) c as String],
    priceAmount: json['priceAmount'] as num?,
  );

  final DateTime at;
  final String action;
  final String stateAfter;

  /// For edits: `text`, `photos`, `contact`, `price`, `availability`, `details`.
  final List<String> changes;
  final num? priceAmount;
}

class DayStat {
  const DayStat({required this.day, required this.views, required this.shares});

  final DateTime day;
  final int views;
  final int shares;
}

class ListingStats {
  const ListingStats({required this.totalViews, required this.totalShares, required this.days});

  factory ListingStats.fromJson(Map<String, Object?> json) => ListingStats(
    totalViews: (json['totalViews']! as num).toInt(),
    totalShares: (json['totalShares']! as num).toInt(),
    days: [
      for (final d in json['days']! as List)
        DayStat(
          day: DateTime.parse((d as Map<String, Object?>)['day']! as String),
          views: (d['views']! as num).toInt(),
          shares: (d['shares']! as num).toInt(),
        ),
    ],
  );

  final int totalViews;
  final int totalShares;

  /// Oldest first, every day of the period (days without views count 0).
  final List<DayStat> days;
}

/// Lifecycle commands without a body, with their path segment.
enum MyAdCommand {
  pause('pause'),
  resume('resume'),
  markRented('mark-rented'),
  confirmAvailability('confirm-availability'),
  archive('archive'),
  resubmit('resubmit');

  const MyAdCommand(this.path);

  final String path;
}
