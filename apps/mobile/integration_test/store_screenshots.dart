import 'package:integration_test/integration_test.dart';

import '../test/store/store_screenshots_test.dart' as store;

/// The store pictures on an iPhone simulator, with Apple's font and status bar. Started by
/// `scripts/ios/store-screenshots.sh`, never by hand: the script takes the pictures.
void main() {
  IntegrationTestWidgetsFlutterBinding.ensureInitialized();
  store.main();
}
