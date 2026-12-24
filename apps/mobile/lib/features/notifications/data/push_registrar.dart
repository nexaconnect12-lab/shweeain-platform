import 'package:flutter_riverpod/flutter_riverpod.dart';

/// Gets this install's push token from the platform (Firebase Cloud Messaging). The Firebase SDK and the project's
/// configuration files come once the owner creates the Firebase project (K-122); until then there is no token, no
/// device is registered and the inbox is the only channel.
abstract interface class PushTokenSource {
  /// Null when push is not available (not configured, or the person refused permission).
  Future<String?> token();

  /// 'android' or 'ios'.
  String get platform;
}

class NoPushTokenSource implements PushTokenSource {
  const NoPushTokenSource();

  @override
  Future<String?> token() async => null;

  @override
  String get platform => 'android';
}

final pushTokenSourceProvider = Provider<PushTokenSource>((ref) => const NoPushTokenSource());
