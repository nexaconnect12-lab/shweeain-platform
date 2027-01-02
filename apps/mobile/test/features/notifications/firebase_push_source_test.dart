import 'package:firebase_core/firebase_core.dart';
import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:shweeain_mobile/features/notifications/data/firebase_push_source.dart';
import 'package:shweeain_mobile/features/notifications/data/push_registrar.dart';

/// Writes down what is asked of Firebase, in order.
class _FakeMessaging extends Fake implements FirebaseMessaging {
  _FakeMessaging({this.appleTokenAfter = 0, this.unregisterFails = false});

  /// Apple's token is there from this question on; null: never.
  final int? appleTokenAfter;
  bool unregisterFails;
  final calls = <String>[];
  int _asked = 0;

  @override
  Stream<String> get onRegistered => const Stream.empty();

  @override
  Future<void> setAutoInitEnabled(bool enabled) async => calls.add('auto $enabled');

  @override
  Future<String?> getAPNSToken() async {
    final after = appleTokenAfter;
    return after != null && _asked++ >= after ? 'apple-token' : null;
  }

  @override
  Future<void> register({String? vapidKey, String? serviceWorkerScriptPath}) async => calls.add('register');

  @override
  Future<void> unregister() async {
    calls.add('unregister');
    if (unregisterFails) {
      throw FirebaseException(plugin: 'firebase_messaging');
    }
  }
}

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();

  setUp(() => FlutterSecureStorage.setMockInitialValues({}));

  FirebasePushSource source(_FakeMessaging messaging, {Duration wait = const Duration(seconds: 1)}) =>
      FirebasePushSource(connect: () async => messaging, appleTokenWait: wait);

  test('Android registers without the steps for Apple', () async {
    final messaging = _FakeMessaging();
    final push = source(messaging);
    await push.register();
    await push.forget();
    expect(messaging.calls, ['register', 'unregister']);
  });

  group('iPhone', () {
    setUp(() => debugDefaultTargetPlatformOverride = TargetPlatform.iOS);
    tearDown(() => debugDefaultTargetPlatformOverride = null);

    test('waits for the token of Apple, then registers', () async {
      final messaging = _FakeMessaging(appleTokenAfter: 2);
      await source(messaging).register();
      expect(messaging.calls, ['auto true', 'register']);
    });

    test('does not register without a token of Apple', () async {
      final messaging = _FakeMessaging(appleTokenAfter: null);
      await source(messaging, wait: Duration.zero).register();
      expect(messaging.calls, ['auto true']);
    });

    test('signing out switches the automatic registration off first', () async {
      final messaging = _FakeMessaging();
      final push = source(messaging);
      await push.register();
      await push.forget();
      expect(messaging.calls, ['auto true', 'register', 'auto false', 'unregister']);
    });

    test('a sign-out that could not reach Google is finished later', () async {
      final messaging = _FakeMessaging(unregisterFails: true);
      final push = source(messaging);
      await push.register();
      await expectLater(push.forget(), throwsA(isA<FirebaseException>()));
      messaging
        ..unregisterFails = false
        ..calls.clear();
      await push.forget();
      expect(messaging.calls, ['auto false', 'unregister']);
      messaging.calls.clear();
      await push.forget();
      expect(messaging.calls, isEmpty);
    });
  });

  test('a phone that never registered contacts nobody at sign-out', () async {
    final messaging = _FakeMessaging();
    await source(messaging).forget();
    expect(messaging.calls, isEmpty);
  });

  test('without the Firebase settings there is no push', () async {
    final push = FirebasePushSource(connect: () async => throw FirebaseException(plugin: 'core'));
    expect(await push.access(ask: false), PushAccess.unavailable);
    await push.register();
  });
}
