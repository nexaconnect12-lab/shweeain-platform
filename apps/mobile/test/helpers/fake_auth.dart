import 'dart:async';

import 'package:shweeain_mobile/core/auth/authenticator.dart';

/// Keycloak stand-in: no browser, scripted answers.
class FakeAuthenticator implements Authenticator {
  FakeAuthenticator({DateTime Function()? clock}) : _clock = clock ?? DateTime.now;

  final DateTime Function() _clock;

  /// Null = the user closes the browser.
  bool cancelSignIn = false;
  AuthFailure? failSignIn;

  /// Failure for the next refresh calls (`sessionEnded` = Keycloak answered invalid_grant).
  AuthFailure? failRefresh;
  Duration lifetime = const Duration(minutes: 5);

  /// When set, refreshes wait for it: lets a test sign out while a refresh is on its way.
  Completer<void>? holdRefresh;

  /// Who the next sign-in is; refreshes keep the account of the last one.
  String subject = 'user-1';

  /// The ID token of the next answers; made up when null.
  String? idToken;

  int signIns = 0;

  /// Sign-ins that asked for the credentials again.
  int identityChecks = 0;
  int refreshes = 0;
  final List<String> endedSessions = [];
  final List<String> refreshTokensSeen = [];

  /// The language of every sign-in page that was opened.
  final List<String> languages = [];

  int _issued = 0;

  AuthTokens _next() {
    _issued++;
    return AuthTokens(
      accessToken: 'access-$_issued',
      expiresAt: _clock().add(lifetime),
      refreshToken: 'refresh-$_issued',
      idToken: idToken ?? 'id-$_issued',
      subject: subject,
    );
  }

  @override
  Future<AuthTokens?> signIn({required String language, bool confirmIdentity = false}) async {
    signIns++;
    languages.add(language);
    if (confirmIdentity) {
      identityChecks++;
    }

    if (failSignIn case final failure?) {
      throw AuthException(failure);
    }

    return cancelSignIn ? null : _next();
  }

  @override
  Future<AuthTokens> refresh(String refreshToken) async {
    refreshes++;
    refreshTokensSeen.add(refreshToken);
    await Future<void>.delayed(Duration.zero);
    if (holdRefresh case final hold?) {
      await hold.future;
    }
    if (failRefresh case final failure?) {
      throw AuthException(failure);
    }

    return _next();
  }

  @override
  Future<void> endSession(String idToken) async => endedSessions.add(idToken);
}

class MemoryTokenStore implements TokenStore {
  MemoryTokenStore({this.refreshToken, this.idToken});

  String? refreshToken;
  String? idToken;

  @override
  Future<({String? idToken, String? refreshToken})> read() async => (refreshToken: refreshToken, idToken: idToken);

  @override
  Future<void> write({required String? refreshToken, required String? idToken}) async {
    this.refreshToken = refreshToken;
    this.idToken = idToken;
  }

  @override
  Future<void> clear() async {
    refreshToken = null;
    idToken = null;
  }
}
