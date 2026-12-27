import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';

/// Asks for the terms of use once for all calls that wait for them. The app sets [open]; the page answers with
/// [answer], also when it closes in any other way.
class TermsGate {
  TermsGate({DateTime Function()? now}) : _now = now ?? DateTime.now;

  /// Calls sent together (several photos) are not asked one after the other after a "Not now".
  static const _holdNo = Duration(seconds: 5);

  final DateTime Function() _now;
  void Function()? open;
  Completer<bool>? _waiting;
  DateTime? _declinedAt;

  Future<bool> ask() {
    if (_waiting case final waiting?) {
      return waiting.future;
    }

    final show = open;
    final declined = _declinedAt;
    if (show == null || (declined != null && _now().difference(declined) < _holdNo)) {
      return Future.value(false);
    }

    final waiting = _waiting = Completer<bool>();
    show();
    return waiting.future;
  }

  void answer({required bool accepted}) {
    final waiting = _waiting;
    if (waiting == null) {
      return;
    }

    _waiting = null;
    _declinedAt = accepted ? null : _now();
    waiting.complete(accepted);
  }
}

final termsGateProvider = Provider<TermsGate>((ref) => TermsGate());
