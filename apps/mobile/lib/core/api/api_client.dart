import 'dart:async';
import 'dart:convert';
import 'dart:io' show IOException;

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:http/http.dart' as http;

import '../auth/auth_controller.dart';
import '../auth/authenticator.dart';
import 'api_config.dart';

/// Why a call failed, in the terms the screens need.
enum ApiFailure {
  /// No API address in this build.
  notConfigured,

  /// No connection, or the server could not be reached (including TLS failures).
  offline,
  timeout,

  /// 429: too many requests.
  rateLimited,

  /// 404.
  notFound,

  /// 410: published once, no longer available.
  gone,

  /// 400 or 413: the request was refused.
  invalid,

  /// 409 `search.stale_cursor`: the results changed; search again from the first page.
  staleCursor,

  /// Any other 409: the request conflicts with the current state (the problem `code` says how).
  conflict,

  /// 401: not signed in, or the session ended.
  unauthorized,

  /// 403: signed in, but the account may not do this.
  forbidden,

  /// 503 with a problem from the API: the feature is not available right now (for example no code provider).
  unavailable,

  /// 5xx, a response the app cannot read, or one that is too large.
  server,
}

class ApiException implements Exception {
  const ApiException(this.failure, {this.status, this.code});

  final ApiFailure failure;
  final int? status;

  /// The stable `code` of the RFC 9457 problem, for example `search.invalid_filter`.
  final String? code;

  @override
  String toString() => 'ApiException($failure, status: $status, code: $code)';
}

/// Supplies the signed-in user's access token (null when signed out); `forceRefresh` after a 401.
typedef AccessTokenSource = Future<String?> Function({bool forceRefresh});

/// JSON over HTTP to the gateway. Never logs URLs, bodies or headers. Requests made with `authenticated: true` carry
/// the access token, only ever to the configured base address.
class ApiClient {
  ApiClient(
    this._client, {
    required ApiConfig config,
    this.tokens,
    this.timeout = const Duration(seconds: 15),
    this.maxResponseBytes = 2 * 1024 * 1024,
  }) : _base = _withSlash(config.apiBaseUrl);

  final AccessTokenSource? tokens;

  /// Paths resolve below the base, so its path always ends with one slash (`https://host/gateway/`).
  static Uri? _withSlash(Uri? base) =>
      base == null || base.path.endsWith('/') ? base : base.replace(path: '${base.path}/');

  final Uri? _base;
  final http.Client _client;

  /// For the whole exchange, reading the body included.
  final Duration timeout;

  /// Larger responses are refused while reading (a 20-item search page is a few tens of KiB).
  final int maxResponseBytes;

  bool get isConfigured => _base != null;

  Future<Map<String, Object?>> getJson(
    String path, {
    Map<String, String>? query,
    String? language,
    bool authenticated = false,
  }) => _call('GET', path, query: query, language: language, authenticated: authenticated);

  Future<Map<String, Object?>> postJson(
    String path,
    Object? body, {
    Map<String, String>? query,
    String? language,
    bool authenticated = false,
  }) => _call('POST', path, body: body, query: query, language: language, authenticated: authenticated);

  Future<Map<String, Object?>> putJson(String path, Object body, {bool authenticated = false}) =>
      _call('PUT', path, body: body, authenticated: authenticated);

  Future<Map<String, Object?>> patchJson(String path, Object body, {bool authenticated = false}) =>
      _call('PATCH', path, body: body, authenticated: authenticated);

  /// For responses without a body (204): returns an empty map.
  Future<Map<String, Object?>> delete(String path, {bool authenticated = false}) =>
      _call('DELETE', path, authenticated: authenticated);

  Future<Map<String, Object?>> _call(
    String method,
    String path, {
    Object? body,
    Map<String, String>? query,
    String? language,
    required bool authenticated,
  }) async {
    final uri = _uri(path, query);
    http.Request build(String? token) {
      final request = http.Request(method, uri)..headers.addAll(_headers(language));
      if (token != null) {
        request.headers['Authorization'] = 'Bearer $token';
      }

      if (body != null) {
        request.headers['Content-Type'] = 'application/json; charset=utf-8';
        request.bodyBytes = utf8.encode(jsonEncode(body));
      }

      return request;
    }

    if (!authenticated) {
      return _send(() => build(null));
    }

    if (!_sameOrigin(uri)) {
      // Never send the bearer token anywhere but the configured API.
      throw const ApiException(ApiFailure.notConfigured);
    }

    final source = tokens;
    if (source == null) {
      throw const ApiException(ApiFailure.unauthorized);
    }

    final token = await _token(source);
    if (token == null) {
      throw const ApiException(ApiFailure.unauthorized);
    }

    try {
      return await _send(() => build(token));
    } on ApiException catch (e) {
      if (e.failure != ApiFailure.unauthorized) {
        rethrow;
      }

      // The token was refused (revoked, or the clock is off): refresh once and try again.
      final fresh = await _token(source, forceRefresh: true);
      if (fresh == null || fresh == token) {
        rethrow;
      }

      return _send(() => build(fresh));
    }
  }

  /// Keycloak unreachable reads as offline; a session that ended as unauthorized. Callers only see [ApiException].
  static Future<String?> _token(AccessTokenSource source, {bool forceRefresh = false}) async {
    try {
      return await source(forceRefresh: forceRefresh);
    } on AuthException catch (e) {
      throw ApiException(switch (e.failure) {
        AuthFailure.unavailable => ApiFailure.offline,
        AuthFailure.notConfigured => ApiFailure.notConfigured,
        AuthFailure.sessionEnded => ApiFailure.unauthorized,
      });
    }
  }

  bool _sameOrigin(Uri uri) {
    final base = _base!;
    return uri.scheme == base.scheme &&
        uri.host == base.host &&
        uri.port == base.port &&
        uri.path.startsWith(base.path);
  }

  Uri _uri(String path, Map<String, String>? query) {
    final base = _base;
    if (base == null) {
      throw const ApiException(ApiFailure.notConfigured);
    }

    final resolved = base.resolve(path.startsWith('/') ? path.substring(1) : path);
    return query == null || query.isEmpty ? resolved : resolved.replace(queryParameters: query);
  }

  static Map<String, String> _headers(String? language) => {
    'Accept': 'application/json',
    if (language != null) 'Accept-Language': language == 'my' ? 'my, en;q=0.5' : 'en, my;q=0.5',
  };

  Future<Map<String, Object?>> _send(http.Request Function() build) async {
    final (int, List<int>) result;
    try {
      result = await _exchange(build()).timeout(timeout);
    } on ApiException {
      rethrow;
    } on TimeoutException {
      throw const ApiException(ApiFailure.timeout);
    } on http.ClientException {
      throw const ApiException(ApiFailure.offline);
    } on IOException {
      // Sockets, TLS handshakes and certificates.
      throw const ApiException(ApiFailure.offline);
    } on Exception {
      throw const ApiException(ApiFailure.server);
    }

    final (status, bytes) = result;
    final json = _decode(bytes);
    if (status >= 200 && status < 300) {
      if (status == 204 || (json == null && bytes.isEmpty && status != 200)) {
        return const {};
      }

      if (json == null) {
        throw ApiException(ApiFailure.server, status: status);
      }

      return json;
    }

    final code = json?['code'] is String ? json!['code']! as String : null;
    throw ApiException(_failureFor(status, code), status: status, code: code);
  }

  /// Sends the request and reads the body, stopping as soon as it is larger than [maxResponseBytes].
  Future<(int, List<int>)> _exchange(http.Request request) async {
    final response = await _client.send(request);
    final declared = response.contentLength;
    if (declared != null && declared > maxResponseBytes) {
      throw ApiException(ApiFailure.server, status: response.statusCode);
    }

    final bytes = <int>[];
    await for (final chunk in response.stream) {
      bytes.addAll(chunk);
      if (bytes.length > maxResponseBytes) {
        throw ApiException(ApiFailure.server, status: response.statusCode);
      }
    }

    return (response.statusCode, bytes);
  }

  /// Null for text that is not a JSON object (the size limit bounds everything else).
  static Map<String, Object?>? _decode(List<int> bytes) {
    try {
      final decoded = jsonDecode(utf8.decode(bytes));
      return decoded is Map<String, Object?> ? decoded : null;
    } on FormatException {
      return null;
    }
  }

  static ApiFailure _failureFor(int status, String? code) => switch (status) {
    400 || 413 || 415 => ApiFailure.invalid,
    401 => ApiFailure.unauthorized,
    403 => ApiFailure.forbidden,
    404 => ApiFailure.notFound,
    409 when code == 'search.stale_cursor' => ApiFailure.staleCursor,
    409 => ApiFailure.conflict,
    410 => ApiFailure.gone,
    429 => ApiFailure.rateLimited,
    503 when code != null => ApiFailure.unavailable,
    _ => ApiFailure.server,
  };
}

final httpClientProvider = Provider<http.Client>((ref) {
  final client = http.Client();
  ref.onDispose(client.close);
  return client;
});

final apiClientProvider = Provider<ApiClient>(
  (ref) => ApiClient(
    ref.watch(httpClientProvider),
    config: ref.watch(apiConfigProvider),
    tokens: ({bool forceRefresh = false}) =>
        ref.read(authControllerProvider.notifier).accessToken(forceRefresh: forceRefresh),
  ),
);
