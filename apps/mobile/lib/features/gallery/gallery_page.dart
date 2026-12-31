import 'package:material_ui/material_ui.dart';

import '../../core/design/tokens.dart';
import '../../core/widgets/adaptive_dialog.dart';
import '../../core/widgets/distance_label.dart';
import '../../core/widgets/empty_state.dart';
import '../../core/widgets/fact_row.dart';
import '../../core/widgets/listing_card.dart';
import '../../core/widgets/fit_text.dart';
import '../../core/widgets/page_scaffold.dart';
import '../../core/widgets/price_label.dart';
import '../../core/widgets/selectable_chips.dart';
import '../../core/widgets/verification_badge.dart';
import '../../l10n/generated/app_localizations.dart';

/// Every design-system component in the current language and theme.
///
/// A tool for design review, the native-speaker copy review (D-20) and golden
/// tests. Colour role names and the type style names are design terms and stay
/// in English. All listing data is synthetic.
class GalleryPage extends StatefulWidget {
  const GalleryPage({super.key});

  @override
  State<GalleryPage> createState() => _GalleryPageState();
}

class _GalleryPageState extends State<GalleryPage> {
  static const _stations = ['Synthetic Harbourside', 'Synthetic Westgate', 'Synthetic Central Town'];

  Set<String> _selectedStations = {'Synthetic Harbourside'};
  bool _cooking = true;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);

    return PageScaffold(
      appBar: AppBar(title: FitText(l10n.galleryTitle)),
      body: ListView(
        padding: const EdgeInsets.fromLTRB(Space.l, 0, Space.l, Space.xxl),
        children: [
          _Section(l10n.galleryColours),
          const _ColourSwatches(),
          _Section(l10n.galleryTypography),
          for (final (name, style) in [
            ('headlineSmall', theme.textTheme.headlineSmall),
            ('titleLarge', theme.textTheme.titleLarge),
            ('titleMedium', theme.textTheme.titleMedium),
            ('bodyLarge', theme.textTheme.bodyLarge),
            ('bodyMedium', theme.textTheme.bodyMedium),
            ('labelLarge', theme.textTheme.labelLarge),
            ('bodySmall', theme.textTheme.bodySmall),
          ])
            Padding(
              padding: const EdgeInsets.only(bottom: Space.s),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(name, style: theme.textTheme.labelSmall?.copyWith(color: theme.colorScheme.onSurfaceVariant)),
                  Text('Find Your Room · စိတ်ကြိုက်အခန်း တို့အိမ်မှာရှာ', style: style),
                ],
              ),
            ),
          _Section(l10n.galleryButtons),
          Wrap(
            spacing: Space.s,
            runSpacing: Space.s,
            children: [
              FilledButton(onPressed: () {}, child: Text(l10n.sampleSearchButton)),
              FilledButton.tonal(onPressed: () {}, child: Text(l10n.sampleSaveButton)),
              OutlinedButton(onPressed: () {}, child: Text(l10n.sampleResetButton)),
              TextButton(onPressed: () {}, child: Text(l10n.dialogCancel)),
              FilledButton(onPressed: null, child: Text(l10n.sampleSearchButton)),
            ],
          ),
          _Section(l10n.galleryInputs),
          TextField(
            keyboardType: TextInputType.number,
            decoration: InputDecoration(label: FitText(l10n.sampleBudgetLabel), helperText: l10n.sampleBudgetHelper),
          ),
          const SizedBox(height: Space.l),
          TextField(
            decoration: InputDecoration(label: FitText(l10n.sampleBudgetLabel), errorText: l10n.sampleBudgetError),
          ),
          _Section(l10n.galleryChips),
          SelectableChips<String>(
            options: _stations,
            selected: _selectedStations,
            labelOf: (station) => station,
            onChanged: (selected) => setState(() => _selectedStations = selected),
          ),
          _Section(l10n.galleryBadges),
          Wrap(
            spacing: Space.s,
            runSpacing: Space.s,
            children: [for (final kind in VerificationKind.values) VerificationBadge(kind: kind)],
          ),
          _Section(l10n.galleryPrices),
          Wrap(
            spacing: Space.xl,
            runSpacing: Space.l,
            children: const [
              PriceLabel(amount: 650, basis: PriceBasis.perPerson),
              PriceLabel(amount: 450, basis: PriceBasis.perBed),
              PriceLabel(amount: 1200, basis: PriceBasis.perRoom),
              PriceLabel(amount: 3800, basis: PriceBasis.perProperty),
            ],
          ),
          _Section(l10n.galleryFacts),
          FactRow(label: l10n.factRoomType, value: l10n.roomTypeMaster),
          FactRow.flag(
            label: l10n.factCooking,
            value: false,
            whenTrue: l10n.valueAllowed,
            whenFalse: l10n.valueNotAllowed,
          ),
          FactRow.flag(
            label: l10n.factCooking,
            value: null,
            whenTrue: l10n.valueAllowed,
            whenFalse: l10n.valueNotAllowed,
          ),
          FactRow(label: l10n.factAvailableFrom, value: null),
          _Section(l10n.galleryDistances),
          for (final meters in const [180, 450, 1250, 2000]) DistanceLabel(meters: meters),
          _Section(l10n.galleryCards),
          ListingCard(
            data: ListingCardData(
              title: l10n.sampleListingComplete,
              priceAmount: 850,
              priceBasis: PriceBasis.perRoom,
              roomType: l10n.roomTypeCommon,
              stationName: 'Synthetic Harbourside',
              stationMeters: 450,
              availableFrom: DateTime(2027, 1, 15),
              verifications: const [VerificationKind.phone, VerificationKind.email],
            ),
            onTap: () {},
          ),
          const SizedBox(height: Space.m),
          ListingCard(
            data: ListingCardData(title: l10n.sampleListingSparse, priceAmount: 420, priceBasis: PriceBasis.perBed),
            onTap: () {},
          ),
          _Section(l10n.galleryEmptyState),
          SizedBox(
            height: 320,
            child: Card(
              child: EmptyState(
                icon: Icons.search_off,
                title: l10n.emptySampleTitle,
                message: l10n.emptySampleMessage,
                action: OutlinedButton(onPressed: () {}, child: Text(l10n.sampleResetButton)),
              ),
            ),
          ),
          _Section(l10n.galleryAdaptive),
          SwitchListTile.adaptive(
            contentPadding: EdgeInsets.zero,
            title: Text(l10n.sampleCookingLabel),
            value: _cooking,
            onChanged: (value) => setState(() => _cooking = value),
          ),
          Align(
            alignment: AlignmentDirectional.centerStart,
            child: FilledButton.tonal(onPressed: () => _showDialog(context), child: Text(l10n.sampleDialogButton)),
          ),
        ],
      ),
    );
  }

  Future<void> _showDialog(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return showConfirmDialog(
      context,
      title: l10n.sampleDialogTitle,
      message: l10n.sampleDialogMessage,
      cancelLabel: l10n.dialogCancel,
      confirmLabel: l10n.dialogRemove,
      destructive: true,
    );
  }
}

class _Section extends StatelessWidget {
  const _Section(this.title);

  final String title;

  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.only(top: Space.xl, bottom: Space.m),
    child: Semantics(header: true, child: Text(title, style: Theme.of(context).textTheme.titleLarge)),
  );
}

class _ColourSwatches extends StatelessWidget {
  const _ColourSwatches();

  @override
  Widget build(BuildContext context) {
    final scheme = Theme.of(context).colorScheme;
    final app = context.appColors;
    final swatches = [
      ('primary', scheme.primary, scheme.onPrimary),
      ('primaryContainer', scheme.primaryContainer, scheme.onPrimaryContainer),
      ('secondaryContainer', scheme.secondaryContainer, scheme.onSecondaryContainer),
      ('tertiaryContainer', scheme.tertiaryContainer, scheme.onTertiaryContainer),
      ('brandGold', app.brandGold, app.onBrandGold),
      ('success', app.successContainer, app.onSuccessContainer),
      ('error', scheme.error, scheme.onError),
      ('surface', scheme.surface, scheme.onSurface),
      ('surfaceContainerHigh', scheme.surfaceContainerHigh, scheme.onSurfaceVariant),
    ];

    return Wrap(
      spacing: Space.s,
      runSpacing: Space.s,
      children: [
        for (final (name, background, foreground) in swatches)
          Container(
            width: 184,
            padding: const EdgeInsets.all(Space.m),
            decoration: BoxDecoration(
              color: background,
              borderRadius: BorderRadius.circular(Radii.m),
              border: Border.all(color: scheme.outlineVariant),
            ),
            child: Text(name, style: Theme.of(context).textTheme.labelMedium?.copyWith(color: foreground)),
          ),
      ],
    );
  }
}
