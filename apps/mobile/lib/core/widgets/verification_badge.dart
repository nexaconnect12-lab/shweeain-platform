import 'package:material_ui/material_ui.dart';

import '../../l10n/generated/app_localizations.dart';
import '../design/tokens.dart';

/// What was checked. Each badge names exactly one check (agreement §8: a badge
/// shows only what was actually verified).
enum VerificationKind {
  /// The ad offers a contact number that the advertiser confirmed with a code and shows (K-79).
  contact,
  phone,
  email,
  identity,
  ownership;

  String label(AppLocalizations l10n) => switch (this) {
    contact => l10n.badgeContactVerified,
    phone => l10n.badgePhoneVerified,
    email => l10n.badgeEmailVerified,
    identity => l10n.badgeIdentityVerified,
    ownership => l10n.badgeOwnershipVerified,
  };
}

class VerificationBadge extends StatelessWidget {
  const VerificationBadge({super.key, required this.kind});

  final VerificationKind kind;

  @override
  Widget build(BuildContext context) {
    final colors = context.appColors;
    final theme = Theme.of(context);

    return Container(
      padding: const EdgeInsets.symmetric(horizontal: Space.s, vertical: Space.xs),
      decoration: BoxDecoration(color: colors.successContainer, borderRadius: BorderRadius.circular(Radii.s)),
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          Icon(Icons.verified_outlined, size: Sizes.iconS, color: colors.onSuccessContainer),
          const SizedBox(width: Space.xs),
          Flexible(
            child: Text(
              kind.label(AppLocalizations.of(context)),
              style: theme.textTheme.labelMedium?.copyWith(color: colors.onSuccessContainer),
            ),
          ),
        ],
      ),
    );
  }
}
