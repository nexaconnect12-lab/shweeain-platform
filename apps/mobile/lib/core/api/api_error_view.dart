import 'package:material_ui/material_ui.dart';

import '../../l10n/generated/app_localizations.dart';
import '../widgets/empty_state.dart';
import 'api_client.dart';

/// A failed request in words, with "Try again" when trying again can help.
class ApiErrorView extends StatelessWidget {
  const ApiErrorView({super.key, required this.error, this.onRetry});

  final Object error;
  final VoidCallback? onRetry;

  static ApiFailure failureOf(Object error) => error is ApiException ? error.failure : ApiFailure.server;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final failure = failureOf(error);
    final (icon, title, message) = switch (failure) {
      ApiFailure.notConfigured => (
        Icons.settings_outlined,
        l10n.errorNotConfiguredTitle,
        l10n.errorNotConfiguredMessage,
      ),
      ApiFailure.offline => (Icons.wifi_off, l10n.errorOfflineTitle, l10n.errorOfflineMessage),
      ApiFailure.timeout => (Icons.hourglass_empty, l10n.errorOfflineTitle, l10n.errorTimeoutMessage),
      ApiFailure.rateLimited => (Icons.hourglass_empty, l10n.errorServerTitle, l10n.errorRateLimitedMessage),
      ApiFailure.invalid => (Icons.tune, l10n.errorServerTitle, l10n.errorInvalidMessage),
      _ => (Icons.error_outline, l10n.errorServerTitle, l10n.errorServerMessage),
    };
    final canRetry = onRetry != null && failure != ApiFailure.notConfigured;
    return EmptyState(
      icon: icon,
      title: title,
      message: message,
      action: canRetry ? FilledButton.tonal(onPressed: onRetry, child: Text(l10n.tryAgain)) : null,
    );
  }
}
