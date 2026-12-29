import 'dart:io';

import 'package:integration_test/integration_test_driver.dart';

/// The computer's side of `integration_test/` (started by `node scripts/e2e/run.mjs`).
/// A run counts only when the test reached its last step.
Future<void> main() => integrationDriver(
  timeout: const Duration(minutes: 10),
  responseDataCallback: (data) async {
    if (data?['finished'] != true) {
      stderr.writeln('The test did not reach its end (a timeout, or no test ran).');
      exit(1);
    }
  },
);
