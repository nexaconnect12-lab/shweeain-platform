import 'package:flutter/foundation.dart' show kDebugMode;
import 'package:flutter_riverpod/flutter_riverpod.dart';

/// Where and how the app signs in (Keycloak, OpenID Connect with PKCE in the system browser, Phase 12).
/// The issuer comes from build settings, never from code (D-03):
///
/// ```
/// flutter run --dart-define=SHWEEAIN_AUTH_ISSUER=http://localhost:58080/realms/shweeain
/// ```
///
/// The issuer must be the address the APIs trust (`Auth:Authority`), because it is written into every token. On the
/// Android emulator, `adb reverse tcp:58080 tcp:58080` makes the computer's Keycloak reachable as `localhost`.
/// Plain `http` is accepted only in debug builds, like [ApiConfig].
class AuthConfig {
  const AuthConfig({
    this.issuer,
    this.clientId = defaultClientId,
    this.redirectUrl = defaultRedirectUrl,
    this.postLogoutRedirectUrl = defaultPostLogoutRedirectUrl,
  });

  /// The public client of the realm (`shweeain-mobile`: no secret, PKCE S256 required).
  static const defaultClientId = 'shweeain-mobile';

  /// Must match the realm's redirect URIs and the Android `appAuthRedirectScheme`.
  static const defaultRedirectUrl = 'com.shweeain.app:/oauthredirect';
  static const defaultPostLogoutRedirectUrl = 'com.shweeain.app:/logout';

  /// OpenID scopes: only what the badge needs (the e-mail address's verified state); no name or profile data.
  static const scopes = ['openid', 'email'];

  /// The realm, for example `https://auth.example/realms/shweeain`. Null: sign-in is not set up in this build.
  final Uri? issuer;
  final String clientId;
  final String redirectUrl;
  final String postLogoutRedirectUrl;

  bool get isConfigured => issuer != null;

  /// Plain-HTTP Keycloak (local development) is allowed only for an `http` issuer, which only debug builds accept.
  bool get allowInsecureConnections => issuer?.scheme == 'http';

  static AuthConfig fromEnvironment() => AuthConfig(
    issuer: parseIssuer(const String.fromEnvironment('SHWEEAIN_AUTH_ISSUER'), allowHttp: kDebugMode),
    clientId: const String.fromEnvironment('SHWEEAIN_AUTH_CLIENT_ID', defaultValue: defaultClientId),
  );

  /// An absolute `https` address (or `http` when allowed) without user, query or fragment, and without a trailing
  /// slash (the issuer is compared exactly); otherwise null.
  static Uri? parseIssuer(String value, {required bool allowHttp}) {
    final uri = Uri.tryParse(value.trim());
    if (uri == null || !uri.hasAuthority || uri.hasQuery || uri.hasFragment || uri.userInfo.isNotEmpty) {
      return null;
    }

    if (uri.scheme != 'https' && !(allowHttp && uri.scheme == 'http')) {
      return null;
    }

    final path = uri.path.endsWith('/') ? uri.path.substring(0, uri.path.length - 1) : uri.path;
    return uri.replace(path: path);
  }
}

final authConfigProvider = Provider<AuthConfig>((ref) => AuthConfig.fromEnvironment());
