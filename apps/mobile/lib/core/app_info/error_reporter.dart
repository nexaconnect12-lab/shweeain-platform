import 'dart:async';
import 'dart:io';

import 'package:flutter/foundation.dart';
import 'package:flutter/painting.dart' show NetworkImageLoadException;
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_riverpod/misc.dart';
import 'package:http/http.dart' as http;

import '../api/api_client.dart';

/// Tells our server where the program failed, and nothing about the person: no account or token, no text of the error
/// (it could repeat what somebody typed), no address of a page with an ID in it. One that cannot be sent is dropped.
class ErrorReporter {
  ErrorReporter({required this._api, required this._build, this.most = 5});

  final ApiClient _api;

  /// The number of the installed version; null when the phone does not say.
  final Future<int?> Function() _build;

  /// Per start of the app: an error that repeats with every frame must not send requests without end.
  final int most;

  /// The pattern of the page shown, for example `/search/listing/:id`. Set by the app once it has a router.
  String? Function()? page;

  final _seen = <String>{};

  /// Catches what nothing else caught. [onError] still writes to the log as before.
  void listen() {
    final before = FlutterError.onError;
    FlutterError.onError = (details) {
      before?.call(details);
      unawaited(report(details.exception, details.stack));
    };
    PlatformDispatcher.instance.onError = (error, stack) {
      unawaited(report(error, stack));
      return false;
    };
  }

  Future<void> report(Object error, StackTrace? stack) async {
    try {
      final kind = kindOf(error);
      final trace = traceOf('${stack ?? ''}');
      if (kind == null || trace.isEmpty || _seen.length >= most || !_seen.add('$kind\n$trace')) {
        return;
      }

      final shown = _page();
      final build = await _build();
      if (build == null) {
        return;
      }

      await _api.postJson('/feedback/v1/app-errors', {
        'platform': defaultTargetPlatform == TargetPlatform.iOS ? 'ios' : 'android',
        'build': build,
        'kind': kind,
        'page': shown,
        'trace': trace,
      });
    } on Object {
      // Reporting an error must never be one.
    }
  }

  String _page() {
    try {
      final shown = page?.call();
      return shown != null && _pagePattern.hasMatch(shown) ? shown : '/';
    } on Object {
      return '/';
    }
  }

  /// The same as the server accepts (AppError.cs).
  static final _pagePattern = RegExp(r'^/[A-Za-z:/-]{0,99}$');

  /// Words of our own, because a release build scrambles the names of classes. Null for what is no fault of the app:
  /// no connection, or an answer of the server that says what is wrong (the server logs its own errors).
  static String? kindOf(Object error) => switch (error) {
    ApiException(failure: ApiFailure.server, :final status) when status == null || status < 400 => 'unreadable_answer',
    ApiException() || ProviderException() => null,
    http.ClientException() || NetworkImageLoadException() || TimeoutException() => null,
    SocketException() || HttpException() || TlsException() => null,
    IOException() => 'io_exception',
    TypeError() => 'type_error',
    NoSuchMethodError() => 'no_such_method',
    RangeError() => 'range_error',
    ArgumentError() => 'argument_error',
    UnsupportedError() => 'unsupported_error',
    ConcurrentModificationError() => 'concurrent_modification',
    StateError() => 'state_error',
    FlutterError() => 'flutter_error',
    AssertionError() => 'assertion_error',
    StackOverflowError() => 'stack_overflow',
    OutOfMemoryError() => 'out_of_memory',
    FormatException() => 'format_exception',
    PlatformException() => 'platform_exception',
    MissingPluginException() => 'missing_plugin',
    _ => 'other',
  };

  static const _mostLines = 40;
  static const _mostCharacters = 7500;

  static final _address = RegExp(r'^#(\d+) +abs [0-9a-f]+(?: virt ([0-9a-f]+))? +(_kDart[A-Za-z]+\+0x[0-9a-f]+)$');
  static final _named = RegExp(
    r'^#\d+ {1,10}[A-Za-z0-9_$.<>,&= -]{1,200} \((?:package|dart):[A-Za-z0-9_./-]{1,200}(?::\d+){0,2}\)$',
  );
  static final _around = RegExp(
    r"^(?:(?:\*\*\* ?){1,20}|build_id: '[0-9a-f]{1,64}'|os: [a-z]+ arch: [a-z0-9]+ comp: [a-z]+ sim: [a-z]+|<asynchronous suspension>)$",
  );

  /// Only the lines a stack trace consists of. Addresses that change with every start are replaced, so that the same
  /// error looks the same on every phone; `flutter symbolize` still reads the rest.
  static String traceOf(String stack) {
    final lines = <String>[];
    var length = 0;
    for (final raw in stack.split('\n')) {
      final line = raw.trim();
      final address = _address.firstMatch(line);
      final kept = address != null
          ? '#${address[1]} abs ${address[2] ?? '0'.padLeft(16, '0')} virt ${address[2] ?? '0'.padLeft(16, '0')} ${address[3]}'
          : _named.hasMatch(line) || _around.hasMatch(line)
          ? line
          : null;
      if (kept == null) {
        continue;
      }

      length += kept.length + 1;
      if (lines.length == _mostLines || length > _mostCharacters) {
        break;
      }

      lines.add(kept);
    }

    return lines.any((line) => line.startsWith('#')) ? lines.join('\n') : '';
  }
}

/// What a page shows as "something went wrong" never reaches the handlers above: Riverpod keeps it.
final class ErrorObserver extends ProviderObserver {
  const ErrorObserver(this._reporter);

  final ErrorReporter _reporter;

  @override
  void providerDidFail(ProviderObserverContext context, Object error, StackTrace stackTrace) =>
      unawaited(_reporter.report(error, stackTrace));
}

/// Null except in release builds of the store.
final errorReporterProvider = Provider<ErrorReporter?>((_) => null);
