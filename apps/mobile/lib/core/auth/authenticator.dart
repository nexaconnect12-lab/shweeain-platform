import 'dart:convert';

import 'package:flutter/services.dart' show PlatformException;
import 'package:flutter_appauth/flutter_appauth.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';

import 'auth_config.dart';

/// Tokens of a sign-in. The access token lives in memory only; the refresh and ID tokens are kept in [TokenStore].
class AuthTokens {
  const AuthTokens({required this.accessToken, required this.expiresAt, this.refreshToken, this.idToken, this.subject});

  final String accessToken;
  final DateTime expiresAt;
  final String? refreshToken;
  final String? idToken;

  /// Whose tokens these are (the `sub` of the access token). Only compared with another sign-in on this device; the
  /// server checks the token itself.
  final String? subject;

  @override
  String toString() => 'AuthTokens(expiresAt: $expiresAt)';
}

/// Why signing in or refreshing failed.
enum AuthFailure {
  /// The build has no issuer.
  notConfigured,

  /// The sign-in session ended (refresh token expired or revoked): sign in again.
  sessionEnded,

  /// Keycloak could not be reached, or another error the user can retry.
  unavailable,
}

class AuthException implements Exception {
  const AuthException(this.failure);

  final AuthFailure failure;

  @override
  String toString() => 'AuthException($failure)';
}

/// The identity provider, behind an interface so tests need no browser.
abstract interface class Authenticator {
  /// Opens the system browser for the Keycloak sign-in (authorisation code with PKCE). Null when the user closed it.
  /// [confirmIdentity] asks for the credentials again even while the browser still has a session.
  /// [language] (`my` or `en`) is the app's language, for the sign-in pages and the e-mails they send.
  Future<AuthTokens?> signIn({required String language, bool confirmIdentity = false});

  Future<AuthTokens> refresh(String refreshToken);

  /// Ends the Keycloak session in the browser. Failures are ignored by the caller: local sign-out always happens.
  Future<void> endSession(String idToken);
}

/// [Authenticator] over AppAuth (Custom Tabs on Android, ASWebAuthenticationSession on iOS). Never logs tokens.
class AppAuthAuthenticator implements Authenticator {
  AppAuthAuthenticator(this._config, [FlutterAppAuth? appAuth]) : _appAuth = appAuth ?? const FlutterAppAuth();

  final AuthConfig _config;
  final FlutterAppAuth _appAuth;

  String get _issuer => _config.issuer?.toString() ?? (throw const AuthException(AuthFailure.notConfigured));

  @override
  Future<AuthTokens?> signIn({required String language, bool confirmIdentity = false}) async {
    try {
      final response = await _appAuth.authorizeAndExchangeCode(
        AuthorizationTokenRequest(
          _config.clientId,
          _config.redirectUrl,
          issuer: _issuer,
          scopes: AuthConfig.scopes,
          promptValues: confirmIdentity ? const ['login'] : null,
          additionalParameters: {'ui_locales': language},
          allowInsecureConnections: _config.allowInsecureConnections,
        ),
      );
      return _tokens(response);
    } on FlutterAppAuthUserCancelledException {
      return null;
    } on PlatformException {
      throw const AuthException(AuthFailure.unavailable);
    }
  }

  @override
  Future<AuthTokens> refresh(String refreshToken) async {
    try {
      final response = await _appAuth.token(
        TokenRequest(
          _config.clientId,
          _config.redirectUrl,
          issuer: _issuer,
          refreshToken: refreshToken,
          scopes: AuthConfig.scopes,
          allowInsecureConnections: _config.allowInsecureConnections,
        ),
      );
      return _tokens(response) ?? (throw const AuthException(AuthFailure.unavailable));
    } on FlutterAppAuthPlatformException catch (e) {
      // OAuth 2.0 (RFC 6749 §5.2): invalid_grant = the refresh token is expired, revoked or for another client.
      throw AuthException(
        e.platformErrorDetails.error == 'invalid_grant' ? AuthFailure.sessionEnded : AuthFailure.unavailable,
      );
    } on PlatformException {
      throw const AuthException(AuthFailure.unavailable);
    }
  }

  @override
  Future<void> endSession(String idToken) async {
    try {
      await _appAuth.endSession(
        EndSessionRequest(
          idTokenHint: idToken,
          postLogoutRedirectUrl: _config.postLogoutRedirectUrl,
          issuer: _issuer,
          allowInsecureConnections: _config.allowInsecureConnections,
        ),
      );
    } on PlatformException {
      // The browser was closed or Keycloak was unreachable; the tokens are dropped locally anyway.
    }
  }

  static AuthTokens? _tokens(TokenResponse response) {
    final access = response.accessToken;
    if (access == null || access.isEmpty) {
      return null;
    }

    return AuthTokens(
      accessToken: access,
      // Without an expiry, treat the token as short-lived so it is refreshed early.
      expiresAt: response.accessTokenExpirationDateTime ?? DateTime.now().add(const Duration(minutes: 1)),
      refreshToken: response.refreshToken,
      idToken: response.idToken,
      subject: subjectOf(access),
    );
  }

  /// The `sub` of a JWT, or null when it cannot be read.
  static String? subjectOf(String jwt) => _claim(jwt, 'sub');

  /// The e-mail address in an ID token, only to show the person which account they use; null when there is none.
  static String? emailOf(String jwt) => _claim(jwt, 'email');

  static String? _claim(String jwt, String name) {
    try {
      final payload = jsonDecode(utf8.decode(base64Url.decode(base64Url.normalize(jwt.split('.')[1]))));
      return payload is Map<String, Object?> && payload[name] is String ? payload[name]! as String : null;
    } on Object {
      return null;
    }
  }
}

/// Keeps the refresh and ID tokens between app starts: Android Keystore-backed encryption, iOS Keychain (this device
/// only, after first unlock). App backups are off (AndroidManifest), so tokens never leave the device that way.
abstract interface class TokenStore {
  Future<({String? refreshToken, String? idToken})> read();

  Future<void> write({required String? refreshToken, required String? idToken});

  Future<void> clear();
}

class SecureTokenStore implements TokenStore {
  SecureTokenStore([FlutterSecureStorage? storage])
    : _storage =
          storage ??
          const FlutterSecureStorage(
            iOptions: IOSOptions(accessibility: KeychainAccessibility.first_unlock_this_device),
          );

  static const _refreshKey = 'auth.refresh_token';
  static const _idKey = 'auth.id_token';

  final FlutterSecureStorage _storage;

  @override
  Future<({String? refreshToken, String? idToken})> read() async {
    try {
      return (refreshToken: await _storage.read(key: _refreshKey), idToken: await _storage.read(key: _idKey));
    } on PlatformException {
      // A store that cannot be read (for example after a device restore) means "signed out".
      return (refreshToken: null, idToken: null);
    }
  }

  @override
  Future<void> write({required String? refreshToken, required String? idToken}) async {
    await _put(_refreshKey, refreshToken);
    await _put(_idKey, idToken);
  }

  Future<void> _put(String key, String? value) =>
      value == null ? _storage.delete(key: key) : _storage.write(key: key, value: value);

  @override
  Future<void> clear() async {
    await _storage.delete(key: _refreshKey);
    await _storage.delete(key: _idKey);
  }
}

final authenticatorProvider = Provider<Authenticator>((ref) => AppAuthAuthenticator(ref.watch(authConfigProvider)));

final tokenStoreProvider = Provider<TokenStore>((ref) => SecureTokenStore());
