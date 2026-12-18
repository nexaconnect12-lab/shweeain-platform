import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart' show Rect;
import 'package:share_plus/share_plus.dart';

/// Opens the system share sheet. Behind an interface so tests never open it.
abstract interface class Sharer {
  /// [origin] anchors the sheet on iPad (the button that opened it).
  Future<void> shareText(String text, {String? subject, Rect? origin});
}

class SystemSharer implements Sharer {
  const SystemSharer();

  @override
  Future<void> shareText(String text, {String? subject, Rect? origin}) =>
      SharePlus.instance.share(ShareParams(text: text, subject: subject, sharePositionOrigin: origin));
}

final sharerProvider = Provider<Sharer>((ref) => const SystemSharer());
