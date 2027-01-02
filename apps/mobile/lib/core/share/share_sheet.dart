import 'package:material_ui/material_ui.dart';
import 'package:qr_flutter/qr_flutter.dart';

import '../../l10n/generated/app_localizations.dart';
import '../design/tokens.dart';

/// Share a listing (FR-SHR-01): the system share sheet (WhatsApp, Telegram, Viber, Facebook and the rest the phone
/// offers) and a QR code of the website link, for showing to someone nearby. Only offered when the website address
/// is set up; the QR code holds the public link only.
Future<void> showShareSheet(BuildContext context, {required Uri link, required Future<void> Function() shareLink}) =>
    showModalBottomSheet<void>(
      context: context,
      showDragHandle: true,
      isScrollControlled: true,
      builder: (sheet) {
        final l10n = AppLocalizations.of(sheet);
        final theme = Theme.of(sheet);
        return SafeArea(
          child: Padding(
            padding: const EdgeInsets.fromLTRB(Space.l, 0, Space.l, Space.l),
            child: Column(
              mainAxisSize: MainAxisSize.min,
              children: [
                Text(l10n.shareSheetTitle, style: theme.textTheme.titleLarge),
                const SizedBox(height: Space.m),
                Semantics(
                  label: l10n.shareQrLabel,
                  image: true,
                  child: ColoredBox(
                    // Dark modules on white, whatever the theme: scanners need the contrast.
                    color: Colors.white,
                    child: Padding(
                      padding: const EdgeInsets.all(Space.m),
                      child: QrImageView(data: link.toString(), size: 200, backgroundColor: Colors.white),
                    ),
                  ),
                ),
                const SizedBox(height: Space.s),
                Text(l10n.shareQrHint, textAlign: TextAlign.center, style: theme.textTheme.bodySmall),
                const SizedBox(height: Space.m),
                SizedBox(
                  width: double.infinity,
                  child: FilledButton.icon(
                    onPressed: () async {
                      Navigator.of(sheet).pop();
                      await shareLink();
                    },
                    icon: Icon(Icons.adaptive.share_outlined),
                    label: Text(l10n.shareSheetLink),
                  ),
                ),
              ],
            ),
          ),
        );
      },
    );
