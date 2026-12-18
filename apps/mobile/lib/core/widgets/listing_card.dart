import 'package:material_ui/material_ui.dart';

import '../../l10n/generated/app_localizations.dart';
import '../design/tokens.dart';
import '../format/formatters.dart';
import 'distance_label.dart';
import 'fact_row.dart';
import 'price_label.dart';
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
    this.roomType,
    this.stationName,
    this.stationMeters,
    this.availableFrom,
    this.verifications = const [],
  });

  final String title;
  final num priceAmount;
  final PriceBasis priceBasis;
  final String? roomType;
  final String? stationName;
  final int? stationMeters;
  final DateTime? availableFrom;
  final List<VerificationKind> verifications;
}

/// A search result card. The real search screen comes in Phase 10.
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
              PriceLabel(amount: data.priceAmount, basis: data.priceBasis),
              const SizedBox(height: Space.s),
              if (data.stationName != null) ...[
                Text(l10n.nearestStation(data.stationName!), style: theme.textTheme.bodyMedium),
                if (data.stationMeters != null) DistanceLabel(meters: data.stationMeters!),
                const SizedBox(height: Space.s),
              ],
              FactRow(label: l10n.factRoomType, value: data.roomType),
              FactRow(
                label: l10n.factAvailableFrom,
                value: data.availableFrom == null ? null : Formatters.date(data.availableFrom!, localeName),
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
