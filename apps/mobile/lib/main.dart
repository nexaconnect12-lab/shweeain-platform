import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import 'app/app.dart';
import 'features/notifications/data/firebase_push_source.dart';
import 'features/notifications/data/push_registrar.dart';

void main() {
  runApp(
    ProviderScope(
      overrides: [pushSourceProvider.overrideWith((ref) => FirebasePushSource())],
      child: const ShweEainApp(),
    ),
  );
}
