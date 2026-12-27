import 'package:material_ui/material_ui.dart';

import '../../l10n/generated/app_localizations.dart';
import '../design/tokens.dart';
import '../design/typography.dart';
import '../format/formatters.dart';

/// What a price covers; matches the API values (`SearchValues.PriceBases`).
enum PriceBasis {
  perPerson('per_person'),
  perBed('per_bed'),
  perRoom('per_room'),
  perProperty('per_property');

  const PriceBasis(this.apiValue);

  final String apiValue;

  static PriceBasis? fromApi(String value) {
    for (final basis in values) {
      if (basis.apiValue == value) {
        return basis;
      }
    }

    return null;
  }

  String label(AppLocalizations l10n) => switch (this) {
    perPerson => l10n.basisPerPerson,
    perBed => l10n.basisPerBed,
    perRoom => l10n.basisPerRoom,
    perProperty => l10n.basisPerProperty,
  };
}

/// A monthly price that always shows its basis (agreement: "prices always
/// carry a pricing basis").
class PriceLabel extends StatelessWidget {
  const PriceLabel({
    super.key,
    required this.amount,
    required this.basis,
    this.currency = 'SGD',
    this.prominent = false,
  });

  final num amount;
  final PriceBasis basis;
  final String currency;

  /// Larger, with the basis on the same line where it fits (the listing card).
  final bool prominent;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final price = Formatters.money(amount, currency: currency);
    final basisText = basis.label(l10n);

    final amountText = Text(
      l10n.pricePerMonth(price),
      style: withWeight(
        prominent ? theme.textTheme.titleLarge! : theme.textTheme.titleMedium!,
        FontWeight.w700,
      ).copyWith(color: theme.colorScheme.primary),
    );
    final basisLabel = Text(
      basisText,
      style: (prominent ? theme.textTheme.bodyMedium : theme.textTheme.bodySmall)?.copyWith(
        color: theme.colorScheme.onSurfaceVariant,
      ),
    );

    return Semantics(
      label: l10n.priceSemantics(price, basisText),
      excludeSemantics: true,
      child: prominent
          ? Wrap(spacing: Space.s, crossAxisAlignment: WrapCrossAlignment.center, children: [amountText, basisLabel])
          : Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              mainAxisSize: MainAxisSize.min,
              children: [amountText, basisLabel],
            ),
    );
  }
}
