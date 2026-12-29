import 'package:flutter/foundation.dart' show kDebugMode;
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../api/api_config.dart';

/// Where shared links point: the public website (Phase 19), from build settings, never from code (D-02, D-03):
///
/// ```
/// flutter run --dart-define=SHWEEAIN_WEB_BASE_URL=https://www.example
/// ```
///
/// Without it, shares carry text only and no QR code is offered.
class ShareLinks {
  const ShareLinks({this.webBaseUrl});

  final Uri? webBaseUrl;

  static ShareLinks fromEnvironment() => ShareLinks(
    webBaseUrl: ApiConfig.parse(const String.fromEnvironment('SHWEEAIN_WEB_BASE_URL'), allowHttp: kDebugMode),
  );

  /// Help, safety and contact in [language]; null when not set up.
  Uri? help(String language) => webBaseUrl?.resolve('${language == 'my' ? 'my' : 'en'}/help');

  /// The privacy notice in [language]; null when not set up.
  Uri? privacy(String language) => webBaseUrl?.resolve('${language == 'my' ? 'my' : 'en'}/privacy');

  /// The terms of use in [language]; null when not set up.
  Uri? terms(String language) => webBaseUrl?.resolve('${language == 'my' ? 'my' : 'en'}/terms');

  /// The website page of a listing in [language] (`my` or `en`, the website's two languages); null when not set up.
  Uri? listing(String id, String language) =>
      webBaseUrl?.resolve('${language == 'my' ? 'my' : 'en'}/listings/${Uri.encodeComponent(id)}');
}

final shareLinksProvider = Provider<ShareLinks>((ref) => ShareLinks.fromEnvironment());
