import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/design/tokens.dart';
import '../../../core/format/formatters.dart';
import '../../../core/widgets/fact_row.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../amenities/amenity_widgets.dart';
import '../../search/ui/search_labels.dart';
import '../data/wanted_models.dart';
import '../state/wanted_state.dart';
import 'wanted_labels.dart';

/// One request in a list: kind, budget, where and when. Never who posted it.
class WantedCard extends StatelessWidget {
  const WantedCard({super.key, required this.ad, required this.onTap, this.trailing});

  final WantedAd ad;
  final VoidCallback onTap;
  final Widget? trailing;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final language = Localizations.localeOf(context).languageCode;
    final c = ad.criteria;
    final lines = <String>[
      if (c != null) WantedLabels.budget(l10n, c),
      if (c != null && c.stations.isNotEmpty) c.stations.map((s) => s.label(language)).join(', '),
      if (c != null && c.areas.isNotEmpty) c.areas.map((a) => a.label(language)).join(', '),
      if (c != null) l10n.wantedMoveInFrom(Formatters.date(c.moveIn, l10n.localeName)),
      if (c == null) l10n.wantedExistingTenantLine,
    ];

    return Card(
      margin: const EdgeInsets.symmetric(horizontal: Space.l, vertical: Space.xs),
      child: Semantics(
        button: true,
        child: InkWell(
          onTap: onTap,
          child: Padding(
            padding: const EdgeInsets.all(Space.l),
            child: Row(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        WantedLabels.kind(l10n, ad.kind),
                        style: theme.textTheme.labelLarge?.copyWith(color: theme.colorScheme.primary),
                      ),
                      const SizedBox(height: Space.xs),
                      for (final line in lines) Text(line, style: theme.textTheme.bodyMedium),
                      if (ad.description(language).isNotEmpty) ...[
                        const SizedBox(height: Space.xs),
                        Text(
                          ad.description(language),
                          maxLines: 2,
                          overflow: TextOverflow.ellipsis,
                          style: theme.textTheme.bodySmall,
                        ),
                      ],
                    ],
                  ),
                ),
                ?trailing,
              ],
            ),
          ),
        ),
      ),
    );
  }
}

/// Everything a request says, for the detail and manage screens.
class WantedSummary extends ConsumerWidget {
  const WantedSummary({super.key, required this.ad});

  final WantedAd ad;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final language = Localizations.localeOf(context).languageCode;
    final options = ref.watch(lifestyleOptionsProvider).value ?? const [];
    String lifestyle(String key) => options.where((o) => o.key == key).firstOrNull?.label(language) ?? key;
    String? list(List<String> values, String? Function(String) label) =>
        values.isEmpty ? l10n.wantedAny : values.map((v) => label(v) ?? v).join(', ');
    final c = ad.criteria;

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(WantedLabels.kind(l10n, ad.kind), style: theme.textTheme.titleLarge),
        if (ad.description(language).isNotEmpty) ...[
          const SizedBox(height: Space.m),
          Text(ad.description(language), style: theme.textTheme.bodyLarge),
        ],
        const SizedBox(height: Space.l),
        if (c != null) ...[
          FactRow(label: l10n.wantedBudgetLabel, value: WantedLabels.budget(l10n, c)),
          // With areas only, "stations: any" would say the opposite of what the person asked for.
          if (c.hasStations || c.areas.isEmpty)
            FactRow(
              label: l10n.wantedStationsLabel,
              value: c.hasStations
                  ? [...c.stations.map((s) => s.label(language)), ...c.lineCodes.map(l10n.stationLineLabel)].join(', ')
                  : l10n.wantedAny,
            ),
          if (c.areas.isNotEmpty)
            FactRow(label: l10n.wantedAreasLabel, value: c.areas.map((a) => a.label(language)).join(', ')),
          if (c.hasStations)
            FactRow(label: l10n.wantedDistanceLabel, value: WantedLabels.distance(l10n, c.maxDistanceM)),
          FactRow(label: l10n.wantedMoveInLabel, value: _moveIn(l10n, c)),
          FactRow(label: l10n.factRoomType, value: list(c.roomTypes, (v) => SearchLabels.roomType(l10n, v))),
          FactRow(label: l10n.filterArrangement, value: list(c.arrangements, (v) => SearchLabels.arrangement(l10n, v))),
          FactRow(
            label: l10n.filterPropertyType,
            value: list(c.propertyTypes, (v) => SearchLabels.propertyType(l10n, v)),
          ),
          FactRow(label: l10n.factCooking, value: list(c.cooking, (v) => SearchLabels.cooking(l10n, v))),
          FactRow(
            label: l10n.filterMaxDeposit,
            value: c.maxDeposit == null ? l10n.wantedAny : Formatters.money(c.maxDeposit!, currency: c.currency),
          ),
          FactRow(label: l10n.wantedPeopleLabel, value: WantedLabels.people(l10n, c.groupSize)),
          if (c.maxSharing != null)
            FactRow(label: l10n.wantedMaxSharingLabel, value: WantedLabels.people(l10n, c.maxSharing!)),
          if (c.leaseMonths != null)
            FactRow(label: l10n.wantedLeaseLabel, value: l10n.wantedLeaseMonths(c.leaseMonths!)),
        ],
        if (c != null && c.preferredAmenities.isNotEmpty) ...[
          const SizedBox(height: Space.s),
          Text(l10n.wantedAmenitiesLabel, style: theme.textTheme.titleMedium),
          AmenityFacts(ids: c.preferredAmenities, note: false),
          const SizedBox(height: Space.s),
        ],
        if (ad.aboutMe.isNotEmpty) FactRow(label: l10n.wantedAboutMeLabel, value: ad.aboutMe.map(lifestyle).join(', ')),
        if (ad.lookingFor.isNotEmpty)
          FactRow(label: l10n.wantedLookingForLabel, value: ad.lookingFor.map(lifestyle).join(', ')),
        FactRow(
          label: l10n.wantedContactLabel,
          value: ad.contactChannels.map((ch) => WantedLabels.channel(l10n, ch)).join(', '),
        ),
        const SizedBox(height: Space.m),
        Text(l10n.wantedContactNote, style: theme.textTheme.bodySmall),
      ],
    );
  }

  static String _moveIn(AppLocalizations l10n, WantedCriteria c) {
    final date = Formatters.date(c.moveIn, l10n.localeName);
    return c.flexibleDays == 0 ? date : l10n.wantedMoveInFlexible(date, c.flexibleDays);
  }
}
