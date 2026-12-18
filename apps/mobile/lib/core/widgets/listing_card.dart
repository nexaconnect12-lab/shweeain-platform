import 'package:material_ui/material_ui.dart';

import '../../l10n/generated/app_localizations.dart';
import '../design/tokens.dart';
import '../format/formatters.dart';
import 'distance_label.dart';
import 'fact_row.dart';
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
    this.roomType,
    this.arrangement,
    this.stationName,
    this.stationCodes = const [],
    this.stationColours = const [],
    this.stationMeters,
    this.availableFrom,
    this.leaseTermsStated = true,
    this.verifications = const [],
  });

  final String title;
  final num priceAmount;
  final PriceBasis priceBasis;
  final String currency;
  final String? roomType;

  /// Shown when given (the API always states it).
  final String? arrangement;
  final String? stationName;

  /// Station codes such as `NS17`, each drawn in its line colour (null: neutral).
  final List<String> stationCodes;
  final List<Color?> stationColours;
  final int? stationMeters;
  final DateTime? availableFrom;

  /// False adds "lease terms not stated" (SEARCH_FILTER_SPECIFICATION §3.6).
  final bool leaseTermsStated;
  final List<VerificationKind> verifications;
}

/// A search result card.
class ListingCard extends StatelessWidget {
  const ListingCard({super.key, required this.data, this.onTap});

  final ListingCardData data;
  final VoidCallback? onTap;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final l10n = AppLocalizations.of(context);
    final localeName = Localizations.localeOf(context).toLanguageTag();

    return Card(
      clipBehavior: Clip.antiAlias,
      child: InkWell(
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.all(Space.l),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(data.title, style: theme.textTheme.titleMedium, maxLines: 2, overflow: TextOverflow.ellipsis),
              const SizedBox(height: Space.s),
              PriceLabel(amount: data.priceAmount, basis: data.priceBasis, currency: data.currency),
              const SizedBox(height: Space.s),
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
              FactRow(label: l10n.factRoomType, value: data.roomType),
              if (data.arrangement != null) FactRow(label: l10n.filterArrangement, value: data.arrangement),
              FactRow(
                label: l10n.factAvailableFrom,
                value: data.availableFrom == null ? null : Formatters.date(data.availableFrom!, localeName),
              ),
              if (!data.leaseTermsStated)
                Text(
                  l10n.leaseTermsNotStated,
                  style: theme.textTheme.bodySmall?.copyWith(color: theme.colorScheme.onSurfaceVariant),
                ),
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
      ),
    );
  }
}
