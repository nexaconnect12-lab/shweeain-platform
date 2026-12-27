import 'dart:async';
import 'dart:convert';
import 'dart:ui' show Locale;

import 'package:flutter_appauth/flutter_appauth.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:shweeain_mobile/core/api/api_client.dart';
import 'package:shweeain_mobile/core/api/api_config.dart';
import 'package:shweeain_mobile/core/auth/auth_config.dart';
import 'package:shweeain_mobile/core/auth/auth_controller.dart';
import 'package:shweeain_mobile/core/auth/authenticator.dart';
import 'package:shweeain_mobile/core/settings/app_settings.dart';
import 'package:shweeain_mobile/core/settings/app_settings_store.dart';

import '../../helpers/fake_auth.dart';
import '../../helpers/test_app.dart';

void main() {
  group('auth configuration', () {
    test('the issuer must be https, or http in debug builds only, and is kept without a trailing slash', () {
      expect(
        AuthConfig.parseIssuer('https://auth.example/realms/shweeain/', allowHttp: false).toString(),
        'https://auth.example/realms/shweeain',
      );
      expect(AuthConfig.parseIssuer('http://localhost:58080/realms/shweeain', allowHttp: false), isNull);
      expect(AuthConfig.parseIssuer('http://localhost:58080/realms/shweeain', allowHttp: true), isNotNull);
      expect(AuthConfig.parseIssuer('https://user@auth.example/realms/x', allowHttp: false), isNull);
      expect(AuthConfig.parseIssuer('https://auth.example/realms/x?a=1', allowHttp: false), isNull);
      expect(AuthConfig.parseIssuer('', allowHttp: true), isNull);
    });

    test('insecure connections are allowed only for an http issuer', () {
      expect(AuthConfig(issuer: Uri.parse('https://auth.example/realms/x')).allowInsecureConnections, isFalse);
      expect(AuthConfig(issuer: Uri.parse('http://localhost:58080/realms/x')).allowInsecureConnections, isTrue);
      expect(const AuthConfig().isConfigured, isFalse);
    });
  });

  test('the sign-in request carries the language and asks again only to confirm the identity', () async {
    final appAuth = _RecordingAppAuth();
    final authenticator = AppAuthAuthenticator(AuthConfig(issuer: Uri.parse('https://auth.test/realms/x')), appAuth);
    await authenticator.signIn(language: 'my');
    await authenticator.signIn(language: 'en', confirmIdentity: true);

    expect(appAuth.requests.map((r) => r.additionalParameters), [
      {'ui_locales': 'my'},
      {'ui_locales': 'en'},
    ]);
    expect(appAuth.requests.map((r) => r.promptValues), [
      null,
      ['login'],
    ]);
  });

  group('confirming the identity', () {
    late FakeAuthenticator authenticator;
    late MemoryTokenStore store;
    late ProviderContainer c;

    setUp(() async {
      authenticator = FakeAuthenticator();
      store = MemoryTokenStore(refreshToken: 'stored');
      c = ProviderContainer(
        overrides: [
          authConfigProvider.overrideWithValue(AuthConfig(issuer: Uri.parse('https://auth.test/realms/x'))),
          authenticatorProvider.overrideWithValue(authenticator),
          tokenStoreProvider.overrideWithValue(store),
          appSettingsStoreProvider.overrideWithValue(MemoryAppSettingsStore()),
        ],
      );
      addTearDown(c.dispose);
      c.read(authControllerProvider);
      await Future<void>.delayed(Duration.zero);
    });

    AuthController auth() => c.read(authControllerProvider.notifier);

    test('the sign-in pages follow the language of the app at that moment', () async {
      c.read(appSettingsProvider.notifier).setLocale(const Locale('my'));
      await auth().confirmIdentity();
      c.read(appSettingsProvider.notifier).setLocale(const Locale('en'));
      await auth().confirmIdentity();
      await auth().signIn();
      expect(authenticator.languages, ['my', 'en', 'en']);
    });

    test('the same person gets the new tokens, and a refresh still running does not bring back old ones', () async {
      await auth().accessToken(); // access-1
      expect(await auth().confirmIdentity(), IdentityCheck.confirmed); // access-2
      expect(await auth().accessToken(), 'access-2');
      expect(store.refreshToken, 'refresh-2');

      final hold = authenticator.holdRefresh = Completer<void>();
      final late = auth().accessToken(forceRefresh: true);
      expect(
        await auth().confirmIdentity().timeout(Duration.zero, onTimeout: () => IdentityCheck.confirmed),
        IdentityCheck.confirmed,
      );
      hold.complete();
      expect(await late, isNull);
      expect(await auth().accessToken(), 'access-3');
      expect(store.refreshToken, 'refresh-3');
    });

    test('another account changes nothing here and its browser session is ended', () async {
      await auth().accessToken();
      authenticator.subject = 'user-2';
      expect(await auth().confirmIdentity(), IdentityCheck.otherAccount);
      expect(store.refreshToken, 'refresh-1');
      expect(await auth().accessToken(), 'access-1');
      expect(authenticator.endedSessions, ['id-2']);
    });

    test('an ended session signs out instead of asking', () async {
      authenticator.failRefresh = AuthFailure.sessionEnded;
      expect(await auth().confirmIdentity(), IdentityCheck.sessionEnded);
      expect(authenticator.identityChecks, 0);
      expect(c.read(authControllerProvider).signedIn, isFalse);
    });
  });

  group('auth controller', () {
    late DateTime now;
    late FakeAuthenticator authenticator;
    late MemoryTokenStore store;

    ProviderContainer container({AuthConfig? config}) {
      final c = ProviderContainer(
        overrides: [
          authConfigProvider.overrideWithValue(config ?? AuthConfig(issuer: Uri.parse('https://auth.test/realms/x'))),
          authenticatorProvider.overrideWithValue(authenticator),
          tokenStoreProvider.overrideWithValue(store),
          authClockProvider.overrideWithValue(() => now),
        ],
      );
      addTearDown(c.dispose);
      return c;
    }

    Future<AuthState> settled(ProviderContainer c) async {
      c.read(authControllerProvider);
      await Future<void>.delayed(Duration.zero);
      return c.read(authControllerProvider);
    }

    setUp(() {
      now = DateTime.utc(2026, 12, 19, 2);
      authenticator = FakeAuthenticator(clock: () => now);
      store = MemoryTokenStore();
    });

    test('without a stored session the app starts signed out; signing in keeps only refresh and ID tokens', () async {
      final c = container();
      expect((await settled(c)).status, AuthStatus.signedOut);

      await c.read(authControllerProvider.notifier).signIn();

      expect(c.read(authControllerProvider).status, AuthStatus.signedIn);
      expect(store.refreshToken, 'refresh-1');
      expect(store.idToken, 'id-1');
      expect(await c.read(authControllerProvider.notifier).accessToken(), 'access-1');
    });

    test('a stored session restores signed in and gets an access token on first use', () async {
      store = MemoryTokenStore(refreshToken: 'stored', idToken: 'id-stored');
      final c = container();
      expect((await settled(c)).status, AuthStatus.signedIn);

      expect(await c.read(authControllerProvider.notifier).accessToken(), 'access-1');
      expect(authenticator.refreshTokensSeen, ['stored']);
      expect(store.refreshToken, 'refresh-1');
    });

    test('closing the browser changes nothing; a failure is shown and can be retried', () async {
      final c = container();
      await settled(c);
      authenticator.cancelSignIn = true;
      await c.read(authControllerProvider.notifier).signIn();
      expect(c.read(authControllerProvider).status, AuthStatus.signedOut);
      expect(c.read(authControllerProvider).failure, isNull);

      authenticator
        ..cancelSignIn = false
        ..failSignIn = AuthFailure.unavailable;
      await c.read(authControllerProvider.notifier).signIn();
      expect(c.read(authControllerProvider).failure, AuthFailure.unavailable);
      expect(c.read(authControllerProvider).busy, isFalse);
    });

    test('the access token is refreshed shortly before it expires, once for concurrent callers', () async {
      final c = container();
      await settled(c);
      final auth = c.read(authControllerProvider.notifier);
      await auth.signIn();

      now = now.add(const Duration(minutes: 4));
      expect(await auth.accessToken(), 'access-1');
      now = now.add(const Duration(seconds: 40));
      final tokens = await Future.wait([auth.accessToken(), auth.accessToken(), auth.accessToken()]);
      expect(tokens, ['access-2', 'access-2', 'access-2']);
      expect(authenticator.refreshes, 1);
      expect(authenticator.refreshTokensSeen, ['refresh-1']);
    });

    test('when Keycloak says the session ended, the app signs out and forgets the tokens', () async {
      store = MemoryTokenStore(refreshToken: 'stored');
      final c = container();
      await settled(c);
      authenticator.failRefresh = AuthFailure.sessionEnded;

      expect(await c.read(authControllerProvider.notifier).accessToken(), isNull);
      expect(c.read(authControllerProvider).status, AuthStatus.signedOut);
      expect(c.read(authControllerProvider).failure, AuthFailure.sessionEnded);
      expect(store.refreshToken, isNull);
    });

    test('an unreachable Keycloak keeps the session for a later try', () async {
      store = MemoryTokenStore(refreshToken: 'stored');
      final c = container();
      await settled(c);
      authenticator.failRefresh = AuthFailure.unavailable;

      await expectLater(c.read(authControllerProvider.notifier).accessToken(), throwsA(isA<AuthException>()));
      expect(c.read(authControllerProvider).status, AuthStatus.signedIn);
      expect(store.refreshToken, 'stored');
    });

    test('signing out forgets the tokens on the device first, then ends the Keycloak session', () async {
      final c = container();
      await settled(c);
      final auth = c.read(authControllerProvider.notifier);
      await auth.signIn();

      await auth.signOut();

      expect(c.read(authControllerProvider).status, AuthStatus.signedOut);
      expect(store.refreshToken, isNull);
      expect(authenticator.endedSessions, ['id-1']);
      expect(await auth.accessToken(), isNull);
    });

    test('signing out while a refresh is on its way does not bring the tokens back', () async {
      store = MemoryTokenStore(refreshToken: 'stored', idToken: 'id-stored');
      final c = container();
      await settled(c);
      final auth = c.read(authControllerProvider.notifier);
      authenticator.holdRefresh = Completer<void>();

      final pending = auth.accessToken();
      await Future<void>.delayed(Duration.zero);
      await auth.signOut();
      authenticator.holdRefresh!.complete();

      expect(await pending, isNull);
      expect(store.refreshToken, isNull);
      expect(c.read(authControllerProvider).status, AuthStatus.signedOut);
      expect(await auth.accessToken(), isNull);
    });

    test("a refresh of the previous user's session never replaces the next user's tokens", () async {
      store = MemoryTokenStore(refreshToken: 'stored', idToken: 'id-stored');
      final c = container();
      await settled(c);
      final auth = c.read(authControllerProvider.notifier);
      authenticator.holdRefresh = Completer<void>();

      final pending = auth.accessToken();
      await Future<void>.delayed(Duration.zero);
      await auth.signOut();
      final hold = authenticator.holdRefresh!;
      authenticator.holdRefresh = null;
      await auth.signIn();
      final mine = store.refreshToken;
      hold.complete();
      await pending;

      expect(store.refreshToken, mine);
      expect(c.read(authControllerProvider).status, AuthStatus.signedIn);
    });

    test('a build without an issuer cannot sign in', () async {
      final c = container(config: const AuthConfig());
      final state = await settled(c);
      expect(state.failure, AuthFailure.notConfigured);
      await c.read(authControllerProvider.notifier).signIn();
      expect(authenticator.signIns, 0);
    });
  });

  group('authenticated API calls', () {
    final config = ApiConfig(apiBaseUrl: Uri.parse('https://api.test/'));

    test('carry the bearer token; public calls never do', () async {
      final seen = <String?>[];
      final api = ApiClient(
        MockClient((r) async {
          seen.add(r.headers['Authorization']);
          return http.Response('{}', 200);
        }),
        config: config,
        tokens: ({bool forceRefresh = false}) async => 'token-a',
      );

      await api.getJson('/profile/v1/me/advertiser', authenticated: true);
      await api.getJson('/search/v1/transit/lines');

      expect(seen, ['Bearer token-a', null]);
    });

    test('signed-in calls never follow redirects or leave the API path (Phase 13)', () async {
      final follows = <bool>[];
      final api = ApiClient(
        MockClient((r) async {
          follows.add(r.followRedirects);
          return http.Response('{}', 200);
        }),
        config: ApiConfig(apiBaseUrl: Uri.parse('https://api.test/api/')),
        tokens: ({bool forceRefresh = false}) async => 'token-a',
      );

      await api.getJson('/profile/v1/me', authenticated: true);
      expect(follows, [false]);
      await expectLater(
        api.getJson('../apix/profile/v1/me', authenticated: true),
        throwsA(isA<ApiException>().having((e) => e.failure, 'failure', ApiFailure.notConfigured)),
      );
      expect(follows, hasLength(1));
    });

    test('a 401 refreshes once and retries; a second 401 is reported', () async {
      var calls = 0;
      final api = ApiClient(
        MockClient((r) async {
          calls++;
          return r.headers['Authorization'] == 'Bearer fresh'
              ? http.Response('{"ok": true}', 200)
              : http.Response(jsonEncode({'code': 'auth.invalid_token'}), 401);
        }),
        config: config,
        tokens: ({bool forceRefresh = false}) async => forceRefresh ? 'fresh' : 'old',
      );
      expect(await api.getJson('/profile/v1/me', authenticated: true), {'ok': true});
      expect(calls, 2);

      final stuck = ApiClient(
        MockClient((_) async => http.Response('{}', 401)),
        config: config,
        tokens: ({bool forceRefresh = false}) async => 'same',
      );
      await expectLater(
        stuck.getJson('/profile/v1/me', authenticated: true),
        throwsA(isA<ApiException>().having((e) => e.failure, 'failure', ApiFailure.unauthorized)),
      );
    });

    test('signed out, an authenticated call is refused without a request', () async {
      var calls = 0;
      final api = ApiClient(
        MockClient((_) async {
          calls++;
          return http.Response('{}', 200);
        }),
        config: config,
        tokens: ({bool forceRefresh = false}) async => null,
      );
      await expectLater(
        api.getJson('/profile/v1/me', authenticated: true),
        throwsA(isA<ApiException>().having((e) => e.failure, 'failure', ApiFailure.unauthorized)),
      );
      expect(calls, 0);
    });

    test('Keycloak unreachable reads as offline, and a session that ended as unauthorized', () async {
      ApiClient api(AuthFailure failure) => ApiClient(
        MockClient((_) async => http.Response('{}', 200)),
        config: config,
        tokens: ({bool forceRefresh = false}) async => throw AuthException(failure),
      );
      await expectLater(
        api(AuthFailure.unavailable).getJson('/profile/v1/me', authenticated: true),
        throwsA(isA<ApiException>().having((e) => e.failure, 'failure', ApiFailure.offline)),
      );
      await expectLater(
        api(AuthFailure.sessionEnded).getJson('/profile/v1/me', authenticated: true),
        throwsA(isA<ApiException>().having((e) => e.failure, 'failure', ApiFailure.unauthorized)),
      );
    });

    test('the bearer token never leaves the configured API', () async {
      final hosts = <String>[];
      final api = ApiClient(
        MockClient((r) async {
          hosts.add(r.url.host);
          return http.Response('{}', 200);
        }),
        config: config,
        tokens: ({bool forceRefresh = false}) async => 't',
      );
      await expectLater(api.getJson('https://elsewhere.test/x', authenticated: true), throwsA(isA<ApiException>()));
      await api.getJson('//elsewhere.test/x', authenticated: true);
      expect(hosts, ['api.test']);
    });

    test('a 204 answer is an empty result', () async {
      final api = ApiClient(
        MockClient((_) async => http.Response('', 204)),
        config: config,
        tokens: ({bool forceRefresh = false}) async => 't',
      );
      expect(await api.delete('/profile/v1/me/contacts/x', authenticated: true), isEmpty);
    });
  });
}

/// Keeps the requests; the browser is closed at once.
class _RecordingAppAuth implements FlutterAppAuth {
  final List<AuthorizationTokenRequest> requests = [];

  @override
  Future<AuthorizationTokenResponse> authorizeAndExchangeCode(AuthorizationTokenRequest request) async {
    requests.add(request);
    throw FlutterAppAuthUserCancelledException(
      code: 'authorize_and_exchange_code_failed',
      platformErrorDetails: FlutterAppAuthPlatformErrorDetails(),
    );
  }

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}
