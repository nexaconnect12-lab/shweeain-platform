import 'dart:async';

import 'package:shweeain_mobile/core/format/formatters.dart';

/// Every test sees the same "today", so a move-in date in the test data never turns into "Available now" by itself.
Future<void> testExecutable(FutureOr<void> Function() testMain) async {
  Formatters.clock = () => DateTime(2026, 12, 20, 12);
  await testMain();
}
