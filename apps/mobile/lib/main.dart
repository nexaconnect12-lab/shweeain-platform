import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:http/http.dart' as http;
import 'package:material_ui/material_ui.dart';

import 'app/app.dart';
import 'core/api/api_client.dart';
import 'core/api/api_config.dart';
import 'core/api/photo_store.dart';
import 'core/app_info/app_version.dart';
import 'core/app_info/error_reporter.dart';
import 'core/settings/app_settings_store.dart';
import 'features/notifications/data/firebase_push_source.dart';
import 'features/notifications/data/push_registrar.dart';
import 'features/search/data/room_store.dart';

Future<void> main() async {
  WidgetsFlutterBinding.ensureInitialized();
  // Debug builds have the log.
  final errors = kReleaseMode
      ? ErrorReporter(
          api: ApiClient(http.Client(), config: ApiConfig.fromEnvironment()),
          build: () async => buildNumberOf(await installedVersion()),
        )
      : null;
  errors?.listen();
  final settings = await const DeviceAppSettingsStore().read();
  runApp(
    ProviderScope(
      observers: [if (errors != null) ErrorObserver(errors)],
      overrides: [
        storedAppSettingsProvider.overrideWithValue(settings),
        errorReporterProvider.overrideWithValue(errors),
        photoStoreProvider.overrideWithValue(PhotoStore.ofDevice()),
        roomStoreProvider.overrideWithValue(RoomStore.ofDevice()),
        pushSourceProvider.overrideWith((ref) => FirebasePushSource()),
      ],
      child: const ShweEainApp(),
    ),
  );
}
