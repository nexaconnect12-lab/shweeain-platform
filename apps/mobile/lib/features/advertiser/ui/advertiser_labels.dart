import 'package:material_ui/material_ui.dart';

import '../../../core/api/api_client.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../data/advertiser_models.dart';

extension AdvertiserTypeLabels on AdvertiserType {
  String label(AppLocalizations l10n) => switch (this) {
    AdvertiserType.owner => l10n.advertiserTypeOwner,
    AdvertiserType.authorisedTenant => l10n.advertiserTypeTenant,
    AdvertiserType.agent => l10n.advertiserTypeAgent,
  };

  String hint(AppLocalizations l10n) => switch (this) {
    AdvertiserType.owner => l10n.advertiserTypeOwnerHint,
    AdvertiserType.authorisedTenant => l10n.advertiserTypeTenantHint,
    AdvertiserType.agent => l10n.advertiserTypeAgentHint,
  };
}

extension ContactKindLabels on ContactKind {
  /// Product names stay as they are in both languages.
  String label(AppLocalizations l10n) => switch (this) {
    ContactKind.phone => l10n.contactKindPhone,
    ContactKind.whatsapp => 'WhatsApp',
    ContactKind.telegram => 'Telegram',
    ContactKind.viber => 'Viber',
  };

  IconData get icon => switch (this) {
    ContactKind.phone => Icons.phone_outlined,
    ContactKind.telegram => Icons.send_outlined,
    ContactKind.whatsapp || ContactKind.viber => Icons.chat_outlined,
  };
}

/// What to tell the user when an advertiser command failed: the API's problem code where it has one.
String advertiserErrorText(AppLocalizations l10n, Object error) {
  if (error is! ApiException) {
    return l10n.actionFailed;
  }

  return switch (error.code) {
    'profile.cea_number_required' || 'profile.cea_number_invalid' => l10n.ceaNumberInvalid,
    'profile.contact_exists' => l10n.contactExists,
    'profile.contact_limit' => l10n.contactLimit,
    'profile.contact_value_invalid' => l10n.contactValueInvalid,
    'profile.code_wrong' => l10n.codeWrong,
    'profile.code_expired' || 'profile.code_missing' => l10n.codeExpired,
    'profile.code_attempts' => l10n.codeAttempts,
    'profile.code_cooldown' => l10n.codeCooldown,
    'profile.code_limit' => l10n.codeLimit,
    'profile.verification_unavailable' => l10n.codeUnavailable,
    'profile.contact_not_verifiable' => l10n.codeCountryUnsupported,
    'profile.declarations_outdated' => l10n.declarationsUpdated,
    _ => switch (error.failure) {
      ApiFailure.offline || ApiFailure.timeout => l10n.errorOfflineMessage,
      ApiFailure.rateLimited => l10n.codeCooldown,
      ApiFailure.unauthorized => l10n.sessionEnded,
      _ => l10n.actionFailed,
    },
  };
}
