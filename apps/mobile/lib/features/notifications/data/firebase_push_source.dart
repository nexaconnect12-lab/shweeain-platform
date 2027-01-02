import 'dart:async';

import 'package:firebase_core/firebase_core.dart';
import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';

import 'push_registrar.dart';

/// Firebase Cloud Messaging (docs/operations/PUSH_SETUP.md). The project's settings come from google-services.json
/// (iPhone: GoogleService-Info.plist) at build time; a build without them has no push. Automatic registration is off
/// (AndroidManifest.xml, Info.plist).
class FirebasePushSource implements PushSource {
  FirebasePushSource({
    this._storage = const FlutterSecureStorage(),
    this._connect = _connectFirebase,
    this._appleTokenWait = const Duration(seconds: 10),
  });

  /// Set while this install is registered with Google: a sign-out that could not reach Google is finished later, and
  /// a phone that never registered never contacts Google.
  static const _registeredKey = 'push_registered';

  final FlutterSecureStorage _storage;
  final Future<FirebaseMessaging> Function() _connect;

  /// How long to wait for Apple's answer on an iPhone.
  final Duration _appleTokenWait;
  final _registrations = StreamController<String>.broadcast();
  late final StreamController<Map<String, Object?>> _opened = StreamController(onListen: _listenToTaps);
  late final Future<FirebaseMessaging?> _messaging = _start();

  static Future<FirebaseMessaging> _connectFirebase() async {
    await Firebase.initializeApp();
    return FirebaseMessaging.instance;
  }

  Future<FirebaseMessaging?> _start() async {
    try {
      final messaging = await _connect();
      messaging.onRegistered.listen(_registrations.add);
      return messaging;
    } on FirebaseException {
      return null;
    } on PlatformException {
      return null;
    } on MissingPluginException {
      return null;
    }
  }

  @override
  Future<PushAccess> access({required bool ask}) async {
    final messaging = await _messaging;
    if (messaging == null) {
      return PushAccess.unavailable;
    }

    var settings = await messaging.getNotificationSettings();
    if (ask && !_allows(settings)) {
      settings = await messaging.requestPermission();
    }

    return _allows(settings) ? PushAccess.allowed : PushAccess.denied;
  }

  static bool _allows(NotificationSettings settings) => switch (settings.authorizationStatus) {
    AuthorizationStatus.authorized || AuthorizationStatus.provisional => true,
    _ => false,
  };

  Future<void> _last = Future.value();

  /// One at a time, in order: a slow unregistration may not end the registration of the next sign-in.
  Future<void> _inOrder(Future<void> Function() action) => _last = _last.catchError((_) {}).then((_) => action());

  @override
  Future<void> register() => _inOrder(_register);

  Future<void> _register() async {
    final messaging = await _messaging;
    if (messaging != null) {
      await _storage.write(key: _registeredKey, value: 'yes');
      if (_isApple && !await _hasAppleToken(messaging)) {
        // Apple did not answer (offline): tried again when the app comes back to the front.
        return;
      }

      await messaging.register();
    }
  }

  static bool get _isApple => defaultTargetPlatform == TargetPlatform.iOS;

  /// On an iPhone pushes travel through Apple. The plugin asks Apple for this phone's address, and passes it on to
  /// Google, only while automatic registration is on; so it is on from here until [forget].
  Future<bool> _hasAppleToken(FirebaseMessaging messaging) async {
    await messaging.setAutoInitEnabled(true);
    const pause = Duration(milliseconds: 250);
    for (var waited = Duration.zero; ; waited += pause) {
      if (await messaging.getAPNSToken() != null) {
        return true;
      }

      if (waited >= _appleTokenWait) {
        return false;
      }

      await Future<void>.delayed(pause);
    }
  }

  @override
  Stream<String> get registrations => _registrations.stream;

  @override
  Future<void> forget() => _inOrder(_forget);

  Future<void> _forget() async {
    if (await _storage.read(key: _registeredKey) == null) {
      return;
    }

    final messaging = await _messaging;
    if (messaging != null) {
      if (_isApple) {
        // First, so that nothing registers again by itself when the next step fails.
        await messaging.setAutoInitEnabled(false);
      }

      await messaging.unregister();
    }

    await _storage.delete(key: _registeredKey);
  }

  @override
  Stream<Map<String, Object?>> get opened => _opened.stream;

  Future<void> _listenToTaps() async {
    final messaging = await _messaging;
    if (messaging == null) {
      return;
    }

    FirebaseMessaging.onMessageOpenedApp.listen((message) => _opened.add(message.data));
    if (await messaging.getInitialMessage() case final first?) {
      _opened.add(first.data);
    }
  }

  @override
  String get platform => defaultTargetPlatform == TargetPlatform.iOS ? 'ios' : 'android';
}
