import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../settings/app_settings.dart';
import 'auth_config.dart';
import 'authenticator.dart';

enum AuthStatus {
  /// Reading the stored session at start.
  restoring,
  signedOut,
  signedIn,
}

/// The answer to "sign in again to confirm it is you".
enum IdentityCheck {
  confirmed,

  /// The browser was closed.
  cancelled,

  /// Someone signed in to a different account; nothing changed on this device.
  otherAccount,

  /// This device is no longer signed in.
  sessionEnded,
  unavailable,
}

class AuthState {
  const AuthState(this.status, {this.busy = false, this.failure, this.email});

  final AuthStatus status;

  /// A sign-in or sign-out is running (buttons are disabled).
  final bool busy;

  /// Why the last sign-in failed, or that the session ended; cleared by the next attempt.
  final AuthFailure? failure;

  /// The address of the signed-in account, to show it; null when signed out or not known.
  final String? email;

  bool get signedIn => status == AuthStatus.signedIn;

  AuthState copyWith({AuthStatus? status, bool? busy, AuthFailure? failure}) =>
      AuthState(status ?? this.status, busy: busy ?? this.busy, failure: failure, email: email);
}

/// The clock of the auth layer, replaceable in tests.
final authClockProvider = Provider<DateTime Function()>((ref) => DateTime.now);

/// The signed-in session. The access token stays in memory and is refreshed shortly before it expires (one refresh at
/// a time); the refresh token is kept in [TokenStore]. When Keycloak says the session ended, the app is signed out.
class AuthController extends Notifier<AuthState> {
  /// Refresh this long before the access token expires, so a request never carries one that expires on the way.
  static const refreshMargin = Duration(seconds: 30);

  AuthTokens? _tokens;
  String? _refreshToken;
  String? _idToken;
  Future<String?>? _refreshing;

  /// Bumped whenever the session changes (sign-in, sign-out, session ended). Work that started under an older session
  /// (a refresh, a restore) drops its result instead of bringing tokens back after a sign-out.
  int _session = 0;

  /// The session the caller started under; compare with [isCurrent] after an await.
  int get session => _session;

  bool isCurrent(int session) => ref.mounted && session == _session;

  Authenticator get _authenticator => ref.read(authenticatorProvider);

  String get _language => ref.read(appSettingsProvider).language;

  String? get _email => switch (_idToken) {
    final token? => AppAuthAuthenticator.emailOf(token),
    null => null,
  };

  TokenStore get _store => ref.read(tokenStoreProvider);

  @override
  AuthState build() {
    if (!ref.watch(authConfigProvider).isConfigured) {
      return const AuthState(AuthStatus.signedOut, failure: AuthFailure.notConfigured);
    }

    unawaited(_restore());
    return const AuthState(AuthStatus.restoring);
  }

  Future<void> _restore() async {
    final session = _session;
    final stored = await _store.read();
    if (!isCurrent(session)) {
      return;
    }

    _refreshToken = stored.refreshToken;
    _idToken = stored.idToken;
    // Optimistic: the first request refreshes the access token, and a session that ended signs the app out then.
    state = _refreshToken == null
        ? const AuthState(AuthStatus.signedOut)
        : AuthState(AuthStatus.signedIn, email: _email);
  }

  Future<void> signIn() async {
    if (state.busy || state.failure == AuthFailure.notConfigured) {
      return;
    }

    final previous = state.status;
    state = state.copyWith(busy: true);
    try {
      final tokens = await _authenticator.signIn(language: _language);
      if (!ref.mounted) {
        return;
      }

      if (tokens == null) {
        state = state.copyWith(busy: false);
        return;
      }

      // A new session: a restore or refresh still running for the previous one is dropped.
      _session++;
      _refreshing = null;
      await _keep(tokens, _session);
      state = AuthState(AuthStatus.signedIn, email: _email);
    } on AuthException catch (e) {
      if (ref.mounted) {
        state = AuthState(
          previous == AuthStatus.restoring ? AuthStatus.signedOut : previous,
          failure: e.failure,
          email: state.email,
        );
      }
    }
  }

  /// Asks for the credentials again before something that cannot be undone or hands over all data (K-55). The new
  /// tokens replace the old ones only when they belong to the same account.
  Future<IdentityCheck> confirmIdentity() async {
    try {
      if (await accessToken() == null) {
        return IdentityCheck.sessionEnded;
      }

      final session = _session;
      final subject = _tokens?.subject;
      final tokens = await _authenticator.signIn(language: _language, confirmIdentity: true);
      if (tokens == null) {
        return IdentityCheck.cancelled;
      }

      if (!isCurrent(session)) {
        return IdentityCheck.sessionEnded;
      }

      if (subject == null || tokens.subject != subject) {
        // Otherwise the next sign-in on this phone would silently use the other person's browser session.
        if (tokens.idToken case final idToken?) {
          await _authenticator.endSession(idToken);
        }

        return IdentityCheck.otherAccount;
      }

      // As in signIn: a refresh still running would bring back tokens of the earlier sign-in.
      _session++;
      _refreshing = null;
      await _keep(tokens, _session);
      return IdentityCheck.confirmed;
    } on AuthException {
      return IdentityCheck.unavailable;
    }
  }

  /// Drops the tokens on this device at once, then ends the Keycloak session in the browser (best effort).
  Future<void> signOut() async {
    if (state.busy) {
      return;
    }

    final idToken = _idToken ?? _tokens?.idToken;
    await _forget();
    state = const AuthState(AuthStatus.signedOut, busy: true);
    if (idToken != null) {
      await _authenticator.endSession(idToken);
    }

    state = const AuthState(AuthStatus.signedOut);
  }

  /// A valid access token, refreshed when needed; null when signed out or the session ended.
  /// [forceRefresh] after a 401: the server no longer accepts the current token.
  Future<String?> accessToken({bool forceRefresh = false}) {
    final tokens = _tokens;
    final now = ref.read(authClockProvider)();
    if (!forceRefresh && tokens != null && tokens.expiresAt.isAfter(now.add(refreshMargin))) {
      return Future.value(tokens.accessToken);
    }

    final pending = _refreshing;
    if (pending != null) {
      return pending;
    }

    final refreshing = _refresh(_session);
    _refreshing = refreshing;
    return refreshing.whenComplete(() {
      if (identical(_refreshing, refreshing)) {
        _refreshing = null;
      }
    });
  }

  Future<String?> _refresh(int session) async {
    final refreshToken = _refreshToken;
    if (refreshToken == null) {
      return null;
    }

    try {
      final tokens = await _authenticator.refresh(refreshToken);
      // Signed out (or in as someone else) meanwhile: the result belongs to a session that no longer exists.
      if (!isCurrent(session)) {
        return null;
      }

      await _keep(tokens, session);
      return tokens.accessToken;
    } on AuthException catch (e) {
      if (!isCurrent(session)) {
        return null;
      }

      if (e.failure == AuthFailure.sessionEnded) {
        await _forget();
        state = const AuthState(AuthStatus.signedOut, failure: AuthFailure.sessionEnded);
        return null;
      }

      rethrow;
    }
  }

  Future<void> _keep(AuthTokens tokens, int session) async {
    if (!isCurrent(session)) {
      return;
    }

    _tokens = tokens;
    // Keycloak may rotate the refresh token; an ID token is returned on sign-in and usually on refresh.
    _refreshToken = tokens.refreshToken ?? _refreshToken;
    _idToken = tokens.idToken ?? _idToken;
    // The address was changed on the sign-in pages. A token without one says nothing about it.
    if (_email case final email? when state.signedIn && state.email != email) {
      state = AuthState(state.status, busy: state.busy, failure: state.failure, email: email);
    }

    await _store.write(refreshToken: _refreshToken, idToken: _idToken);
  }

  Future<void> _forget() async {
    _session++;
    _refreshing = null;
    _tokens = null;
    _refreshToken = null;
    _idToken = null;
    await _store.clear();
  }
}

final authControllerProvider = NotifierProvider<AuthController, AuthState>(AuthController.new);
