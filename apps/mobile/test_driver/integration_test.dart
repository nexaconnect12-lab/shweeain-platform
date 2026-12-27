import 'package:integration_test/integration_test_driver.dart';

/// The computer's side of `integration_test/` (started by `node scripts/e2e/run.mjs`).
Future<void> main() => integrationDriver(timeout: const Duration(minutes: 10));
