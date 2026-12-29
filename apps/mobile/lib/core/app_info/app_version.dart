import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

const appInfoChannel = MethodChannel('shweeain/app_info');

/// The installed version as the store shows it, for example `1.0.0 (9)` (MainActivity.kt); null where the device does
/// not say (iOS has no code for it yet).
final appVersionProvider = FutureProvider<String?>((ref) async {
  try {
    return await appInfoChannel.invokeMethod<String>('version');
  } on PlatformException {
    return null;
  } on MissingPluginException {
    return null;
  }
}, retry: (_, _) => null);

/// The number in brackets, which counts up with every build; null when it cannot be read.
int? buildNumberOf(String? version) => int.tryParse(RegExp(r'\((\d+)\)$').firstMatch(version ?? '')?.group(1) ?? '');
