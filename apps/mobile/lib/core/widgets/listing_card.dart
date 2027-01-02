import 'dart:math' as math;

import 'package:material_ui/material_ui.dart';

import '../../l10n/generated/app_localizations.dart';
import '../design/tokens.dart';
import '../format/age.dart';
import '../format/formatters.dart';
import 'distance_label.dart';
import 'listing_photo.dart';
import 'price_label.dart';
import 'station_code.dart';
import 'verification_badge.dart';

/// What a listing card shows. Null means the advertiser did not say.
///
/// The price basis is required: a listing whose basis cannot be read from the
/// API (`PriceBasis.fromApi` returns null) is skipped and logged, never shown
/// with a guessed basis (Phase 10 tests this).
@immutable
class ListingCardData {
  const ListingCardData({
    required this.title,
    required this.priceAmount,
    required this.priceBasis,
    this.currency = 'SGD',
    this.coverPhotoId,
    this.photoIds = const [],
    this.photoCount,
    this.roomType,
    this.arrangement,
    this.forGender,
    this.stationName,
    this.stationCodes = const [],
    this.stationColours = const [],
    this.stationMeters,
    this.pointDistance,
    this.availableFrom,
    this.listedAt,
    this.leaseTermsStated = true,
    this.verifications = const [],
  });

  final String title;
  final num priceAmount;
  final PriceBasis priceBasis;
  final String currency;

  /// The first photo; a listing without photos shows no empty frame.
  final String? coverPhotoId;

  /// All photos in display order, swiped sideways on the card. Empty when not known: then only the cover shows.
  final List<String> photoIds;

  /// How many photos the listing has; shown on the cover from two up.
  final int? photoCount;
  final String? roomType;

  final String? arrangement;

  /// "Male only" or "Female only"; nothing is shown for null.
  final String? forGender;
  final String? stationName;

  /// Station codes such as `NS17`, each drawn in its line colour (null: neutral).
  final List<String> stationCodes;
  final List<Color?> stationColours;
  final int? stationMeters;

  /// How far the room is from the searched postal code, in words.
  final String? pointDistance;
  final DateTime? availableFrom;

  /// When the ad was published; left out when not known.
  final DateTime? listedAt;

  /// False adds "lease terms not stated" (SEARCH_FILTER_SPECIFICATION §3.6).
  final bool leaseTermsStated;
  final List<VerificationKind> verifications;
}

/// A search result card: the cover photo across the top, then price, title, facts and the nearest station.
class ListingCard extends StatelessWidget {
  const ListingCard({super.key, required this.data, this.onTap, this.action});

  /// Keeps the photo from filling a tablet screen.
  static const double maxPhotoHeight = 280;
  static const double photoAspectRatio = 1.6;

  final ListingCardData data;
  final VoidCallback? onTap;

  /// A button in the top corner (the heart), beside the card's own tap area so both can be reached on their own.
  final Widget? action;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final l10n = AppLocalizations.of(context);
    final localeName = Localizations.localeOf(context).toLanguageTag();
    final photo = data.coverPhotoId;
    final price = PriceLabel(
      amount: data.priceAmount,
      basis: data.priceBasis,
      currency: data.currency,
      prominent: true,
    );
    final action = this.action;

    return Card(
      clipBehavior: Clip.antiAlias,
      child: Stack(
        children: [
          Semantics(
            button: onTap != null,
            child: InkWell(
              onTap: onTap,
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  _CardPhotos(
                    // A card reused for another listing starts at its cover again.
                    key: ValueKey(photo),
                    ids: data.photoIds.isEmpty ? [?photo] : data.photoIds,
                    count: data.photoCount,
                  ),
                  Padding(
                    padding: const EdgeInsets.all(Space.l),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        price,
                        const SizedBox(height: Space.xs),
                        Text(
                          data.title,
                          style: theme.textTheme.titleMedium,
                          maxLines: 2,
                          overflow: TextOverflow.ellipsis,
                        ),
                        const SizedBox(height: Space.s),
                        if (data.pointDistance != null) ...[
                          Row(
                            children: [
                              Icon(Icons.place_outlined, size: Sizes.iconS, color: theme.colorScheme.primary),
                              const SizedBox(width: Space.xs),
                              Flexible(child: Text(data.pointDistance!, style: theme.textTheme.bodyMedium)),
                            ],
                          ),
                          const SizedBox(height: Space.xs),
                        ],
                        if (data.stationName != null) ...[
                          Wrap(
                            spacing: Space.xs,
                            runSpacing: Space.xs,
                            crossAxisAlignment: WrapCrossAlignment.center,
                            children: [
                              for (var i = 0; i < data.stationCodes.length; i++)
                                StationCode(
                                  code: data.stationCodes[i],
                                  colour: i < data.stationColours.length ? data.stationColours[i] : null,
                                ),
                              Text(l10n.nearestStation(data.stationName!), style: theme.textTheme.bodyMedium),
                            ],
                          ),
                          if (data.stationMeters != null) DistanceLabel(meters: data.stationMeters!),
                          const SizedBox(height: Space.s),
                        ],
                        Wrap(
                          spacing: Space.l,
                          runSpacing: Space.xs,
                          children: [
                            _Fact(icon: Icons.bed_outlined, label: l10n.factRoomType, value: data.roomType),
                            _Fact(icon: Icons.group_outlined, label: l10n.filterArrangement, value: data.arrangement),
                            if (data.forGender != null)
                              _Fact(icon: Icons.wc_outlined, label: l10n.forGenderLabel, value: data.forGender),
                            if (data.availableFrom case final from? when Formatters.isNow(from))
                              _Fact(icon: Icons.event_outlined, label: l10n.factAvailableFrom, value: l10n.availableNow)
                            else
                              _Fact(
                                icon: Icons.event_outlined,
                                label: l10n.factAvailableFrom,
                                value: data.availableFrom == null
                                    ? null
                                    : Formatters.date(data.availableFrom!, localeName),
                                showLabel: true,
                              ),
                          ],
                        ),
                        if (!data.leaseTermsStated) ...[
                          const SizedBox(height: Space.xs),
                          Text(
                            l10n.leaseTermsNotStated,
                            style: theme.textTheme.bodySmall?.copyWith(color: theme.colorScheme.onSurfaceVariant),
                          ),
                        ],
                        if (data.listedAt != null) ...[
                          const SizedBox(height: Space.xs),
                          Text(
                            withAge(
                              l10n,
                              l10n.cardListedOn(Formatters.date(data.listedAt!.toLocal(), localeName)),
                              data.listedAt!,
                            ),
                            style: theme.textTheme.bodySmall?.copyWith(color: theme.colorScheme.onSurfaceVariant),
                          ),
                        ],
                        if (data.verifications.isNotEmpty) ...[
                          const SizedBox(height: Space.s),
                          Wrap(
                            spacing: Space.s,
                            runSpacing: Space.s,
                            children: [for (final kind in data.verifications) VerificationBadge(kind: kind)],
                          ),
                        ],
                      ],
                    ),
                  ),
                ],
              ),
            ),
          ),
          if (action != null) PositionedDirectional(top: Space.xs, end: Space.xs, child: action),
        ],
      ),
    );
  }
}

/// The photos across the card, the cover first, swiped sideways; without any, [NoPhoto] in the same place. The corner shows the position ("2 / 5"), or only the
/// number of photos when the others are not known. Photos load when they are swiped to.
class _CardPhotos extends StatefulWidget {
  const _CardPhotos({super.key, required this.ids, required this.count});

  final List<String> ids;
  final int? count;

  @override
  State<_CardPhotos> createState() => _CardPhotosState();
}

class _CardPhotosState extends State<_CardPhotos> {
  int _page = 0;

  @override
  void didUpdateWidget(_CardPhotos old) {
    super.didUpdateWidget(old);
    // The advertiser may have removed photos meanwhile.
    if (_page >= widget.ids.length) {
      _page = math.max(0, widget.ids.length - 1);
    }
  }

  @override
  Widget build(BuildContext context) {
    final scheme = Theme.of(context).colorScheme;
    final ids = widget.ids;
    final several = ids.length > 1;
    final count = several ? ids.length : widget.count;
    return LayoutBuilder(
      builder: (context, constraints) => SizedBox(
        height: math.min(constraints.maxWidth / ListingCard.photoAspectRatio, ListingCard.maxPhotoHeight),
        child: ids.isEmpty
            ? const NoPhoto()
            : Stack(
                fit: StackFit.expand,
                children: [
                  // The card is read as its text; the photos add nothing a screen reader could say. The ad's page has them all.
                  ExcludeSemantics(
                    child: several
                        ? PageView.builder(
                            itemCount: ids.length,
                            onPageChanged: (page) => setState(() => _page = page),
                            itemBuilder: (_, i) => ListingPhoto(id: ids[i], size: PhotoSize.medium),
                          )
                        : ListingPhoto(id: ids.first, size: PhotoSize.medium),
                  ),
                  if (count != null && count > 1)
                    PositionedDirectional(
                      end: Space.s,
                      bottom: Space.s,
                      // Swipes and taps on the label belong to the photo.
                      child: IgnorePointer(
                        child: DecoratedBox(
                          decoration: BoxDecoration(
                            color: scheme.inverseSurface,
                            borderRadius: BorderRadius.circular(Radii.s),
                          ),
                          child: Padding(
                            padding: const EdgeInsets.symmetric(horizontal: Space.s, vertical: Space.xs),
                            child: Row(
                              mainAxisSize: MainAxisSize.min,
                              spacing: Space.xs,
                              children: [
                                Icon(Icons.photo_library_outlined, size: Sizes.iconS, color: scheme.onInverseSurface),
                                Text(
                                  several ? '${_page + 1} / $count' : '$count',
                                  semanticsLabel: AppLocalizations.of(context).cardPhotoCount(count),
                                  style: Theme.of(context).textTheme.labelMedium
                                      ?.copyWith(color: scheme.onInverseSurface),
                                ),
                              ],
                            ),
                          ),
                        ),
                      ),
                    ),
                ],
              ),
      ),
    );
  }
}

/// A short fact with an icon. The label is always read aloud; it is shown when asked for, and for an unknown value,
/// where "Not stated" alone would not say what is missing.
class _Fact extends StatelessWidget {
  const _Fact({required this.icon, required this.label, required this.value, this.showLabel = false});

  final IconData icon;
  final String label;
  final String? value;
  final bool showLabel;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final muted = theme.colorScheme.onSurfaceVariant;
    final known = value != null;
    final text = value ?? AppLocalizations.of(context).notStated;
    return Semantics(
      label: '$label: $text',
      excludeSemantics: true,
      child: Row(
        mainAxisSize: MainAxisSize.min,
        spacing: Space.xs,
        children: [
          Icon(icon, size: Sizes.iconS + 2, color: muted),
          Flexible(
            child: Text(
              showLabel || !known ? '$label: $text' : text,
              style: known ? theme.textTheme.bodyMedium : theme.textTheme.bodyMedium?.copyWith(color: muted),
            ),
          ),
        ],
      ),
    );
  }
}
