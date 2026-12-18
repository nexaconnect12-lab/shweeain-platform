import 'package:cupertino_ui/cupertino_ui.dart' show CupertinoAlertDialog, CupertinoDialogAction;
import 'package:material_ui/material_ui.dart';

/// A confirmation dialog: an iOS alert on Apple platforms, Material elsewhere.
///
/// The iOS alert normally forces its own text styles (system font, tight line
/// height, negative letter spacing), which clip stacked Myanmar letters. Every
/// text here therefore gets a complete style from the app theme, with the
/// bundled Myanmar font and the Myanmar line heights. Returns true when the
/// user confirms.
Future<bool> showConfirmDialog(
  BuildContext context, {
  required String title,
  required String message,
  required String cancelLabel,
  required String confirmLabel,
  bool destructive = false,
}) async {
  final theme = Theme.of(context);
  final apple = switch (theme.platform) {
    TargetPlatform.iOS || TargetPlatform.macOS => true,
    _ => false,
  };

  TextStyle fixed(TextStyle? style, {Color? color}) =>
      (style ?? const TextStyle()).copyWith(inherit: false, color: color, letterSpacing: 0);

  final confirmed = await showDialog<bool>(
    context: context,
    builder: (dialogContext) {
      // Close with the dialog's own navigator (the root one), not the tab's.
      void close(bool result) => Navigator.of(dialogContext).pop(result);
      final scheme = theme.colorScheme;

      if (apple) {
        final actionStyle = fixed(theme.textTheme.titleMedium, color: scheme.primary);
        return CupertinoAlertDialog(
          title: Text(title, style: fixed(theme.textTheme.titleMedium, color: scheme.onSurface)),
          content: Text(message, style: fixed(theme.textTheme.bodyMedium, color: scheme.onSurfaceVariant)),
          actions: [
            CupertinoDialogAction(
              onPressed: () => close(false),
              child: Text(cancelLabel, style: actionStyle),
            ),
            CupertinoDialogAction(
              isDestructiveAction: destructive,
              onPressed: () => close(true),
              child: Text(confirmLabel, style: destructive ? actionStyle.copyWith(color: scheme.error) : actionStyle),
            ),
          ],
        );
      }

      return AlertDialog(
        title: Text(title),
        content: Text(message),
        actions: [
          TextButton(onPressed: () => close(false), child: Text(cancelLabel)),
          TextButton(
            onPressed: () => close(true),
            style: destructive ? TextButton.styleFrom(foregroundColor: scheme.error) : null,
            child: Text(confirmLabel),
          ),
        ],
      );
    },
  );
  return confirmed ?? false;
}
