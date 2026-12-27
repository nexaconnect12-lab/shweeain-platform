import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import 'app/app.dart';
import 'core/settings/app_settings_store.dart';
import 'features/notifications/data/firebase_push_source.dart';
import 'features/notifications/data/push_registrar.dart';

Future<void> main() async {
  WidgetsFlutterBinding.ensureInitialized();
  final settings = await const DeviceAppSettingsStore().read();
  runApp(
    ProviderScope(
      overrides: [
        storedAppSettingsProvider.overrideWithValue(settings),
        pushSourceProvider.overrideWith((ref) => FirebasePushSource()),
      ],
      child: const ShweEainApp(),
    ),
  );
}
