import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

const appInfoChannel = MethodChannel('shweeain/app_info');

/// The installed version as the store shows it, for example `1.0.0 (9)` (MainActivity.kt, AppDelegate.swift); null
/// where the device does not say.
final appVersionProvider = FutureProvider<String?>((ref) => installedVersion(), retry: (_, _) => null);

Future<String?> installedVersion() async {
  try {
    return await appInfoChannel.invokeMethod<String>('version');
  } on PlatformException {
    return null;
  } on MissingPluginException {
    return null;
  }
}

/// The number in brackets, which counts up with every build; null when it cannot be read.
int? buildNumberOf(String? version) => int.tryParse(RegExp(r'\((\d+)\)$').firstMatch(version ?? '')?.group(1) ?? '');
