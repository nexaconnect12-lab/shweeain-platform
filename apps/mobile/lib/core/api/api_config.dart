import 'package:flutter/foundation.dart' show kDebugMode;
import 'package:flutter_riverpod/flutter_riverpod.dart';

/// Where the app finds the APIs. The address comes from build settings, never from code (D-03):
///
/// ```
/// flutter run --dart-define=SHWEEAIN_API_BASE_URL=http://10.0.2.2:5110
/// ```
///
/// `10.0.2.2` is the development computer as seen from the Android emulator. Plain `http` is accepted only in debug
/// builds: profile and release builds treat an `http` address as not configured. This check is the control for the
/// app's own requests (Dart sockets do not follow the Android network security config); that config and iOS App
/// Transport Security are defence in depth for native code.
class ApiConfig {
  const ApiConfig({this.apiBaseUrl});

  /// The gateway, for example `https://api.example`. Null: search shows "not set up".
  final Uri? apiBaseUrl;

  static ApiConfig fromEnvironment() =>
      ApiConfig(apiBaseUrl: parse(const String.fromEnvironment('SHWEEAIN_API_BASE_URL'), allowHttp: kDebugMode));

  /// An absolute `https` address (or `http` when allowed) without user, query or fragment; otherwise null.
  static Uri? parse(String value, {required bool allowHttp}) {
    final uri = Uri.tryParse(value.trim());
    if (uri == null || !uri.hasAuthority || uri.hasQuery || uri.hasFragment || uri.userInfo.isNotEmpty) {
      return null;
    }

    final schemeAllowed = uri.scheme == 'https' || (allowHttp && uri.scheme == 'http');
    if (!schemeAllowed) {
      return null;
    }

    // Paths are resolved against this base, so it always ends with one slash.
    final path = uri.path.endsWith('/') ? uri.path : '${uri.path}/';
    return uri.replace(path: path);
  }
}

final apiConfigProvider = Provider<ApiConfig>((ref) => ApiConfig.fromEnvironment());
