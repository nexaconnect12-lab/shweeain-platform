import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

/// Whether this phone may show our pushes.
enum PushAccess {
  /// Push is not set up in this build, or the phone has no push service.
  unavailable,

  /// The person said no, or switched our notifications off in the phone's settings.
  denied,
  allowed,
}

/// The phone's push service (Firebase Cloud Messaging, ADR-0016). Nothing here contacts it before [register],
/// and that happens only after sign-in and with permission.
abstract interface class PushSource {
  /// The phone's answer; with [ask] it may show its question (Android itself stops showing it after two refusals).
  Future<PushAccess> access({required bool ask});

  /// Registers this install with the push service; its ID then comes through [registrations].
  Future<void> register();

  /// The ID pushes are sent to (Firebase installation ID), after each registration. It can change now and then.
  Stream<String> get registrations;

  /// Ends the registration, so nothing arrives here any more, also when our server could not be told. Does nothing
  /// when this install was never registered; when it fails (offline), the next call tries again.
  Future<void> forget();

  /// The data of each push the person tapped, the one that started the app included.
  Stream<Map<String, Object?>> get opened;

  /// 'android' or 'ios'.
  String get platform;
}

/// No push: tests, and every build without the Firebase settings.
class NoPushSource implements PushSource {
  const NoPushSource();

  @override
  Future<PushAccess> access({required bool ask}) async => PushAccess.unavailable;

  @override
  Future<void> register() async {}

  @override
  Stream<String> get registrations => const Stream.empty();

  @override
  Future<void> forget() async {}

  @override
  Stream<Map<String, Object?>> get opened => const Stream.empty();

  @override
  String get platform => 'android';
}

/// main.dart puts the real one here.
final pushSourceProvider = Provider<PushSource>((ref) => const NoPushSource());

const notificationsChannel = MethodChannel('shweeain/notifications');

/// Opens our page in the phone's notification settings (MainActivity.kt); false when the device cannot.
Future<bool> openPhoneNotificationSettings() => _open('openSettings');

/// Opens the phone's own page about our app, where battery use and starting by itself are allowed.
Future<bool> openPhoneAppSettings() => _open('openAppSettings');

Future<bool> _open(String page) async {
  try {
    return await notificationsChannel.invokeMethod<bool>(page) ?? false;
  } on PlatformException {
    return false;
  } on MissingPluginException {
    return false;
  }
}

final openPhoneNotificationSettingsProvider = Provider<Future<bool> Function()>((ref) => openPhoneNotificationSettings);
final openPhoneAppSettingsProvider = Provider<Future<bool> Function()>((ref) => openPhoneAppSettings);
