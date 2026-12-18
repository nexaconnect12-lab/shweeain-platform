import 'dart:async';
import 'dart:convert';
import 'dart:io' show IOException;

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:http/http.dart' as http;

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

/// JSON over HTTP to the gateway. Never logs URLs, bodies or headers.
class ApiClient {
  ApiClient(
    this._client, {
    required ApiConfig config,
    this.timeout = const Duration(seconds: 15),
    this.maxResponseBytes = 2 * 1024 * 1024,
  }) : _base = _withSlash(config.apiBaseUrl);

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

  Future<Map<String, Object?>> getJson(String path, {Map<String, String>? query, String? language}) =>
      _send(() => http.Request('GET', _uri(path, query))..headers.addAll(_headers(language)));

  Future<Map<String, Object?>> postJson(String path, Object body, {Map<String, String>? query, String? language}) =>
      _send(
        () => http.Request('POST', _uri(path, query))
          ..headers.addAll({..._headers(language), 'Content-Type': 'application/json; charset=utf-8'})
          ..bodyBytes = utf8.encode(jsonEncode(body)),
      );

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
    404 => ApiFailure.notFound,
    409 when code == 'search.stale_cursor' => ApiFailure.staleCursor,
    410 => ApiFailure.gone,
    429 => ApiFailure.rateLimited,
    _ => ApiFailure.server,
  };
}

final httpClientProvider = Provider<http.Client>((ref) {
  final client = http.Client();
  ref.onDispose(client.close);
  return client;
});

final apiClientProvider = Provider<ApiClient>(
  (ref) => ApiClient(ref.watch(httpClientProvider), config: ref.watch(apiConfigProvider)),
);
