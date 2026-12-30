import '../../l10n/generated/app_localizations.dart';
import 'formatters.dart';

/// [text], a sentence with the date of [at], with how long ago that was in its first seven days:
/// `Listed Dec 29, 2026 (18h ago)`. Older ads show the date alone.
String withAge(AppLocalizations l10n, String text, DateTime at) {
  final hours = Formatters.clock().difference(at).inHours;
  final ago = switch (hours) {
    < 0 || >= 7 * 24 => null,
    0 => l10n.agoNow,
    < 24 => l10n.agoHours(hours),
    _ => l10n.agoDays(hours ~/ 24),
  };
  return ago == null ? text : '$text ($ago)';
}
