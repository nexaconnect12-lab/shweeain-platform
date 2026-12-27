import 'dart:async';

import 'package:shweeain_mobile/features/notifications/data/push_registrar.dart';

/// The phone's push service without Google.
class FakePushSource implements PushSource {
  FakePushSource({this.current = PushAccess.allowed, PushAccess? answer}) : answer = answer ?? current;

  /// What the phone allows now, and what the person answers when asked.
  PushAccess current;
  PushAccess answer;

  int questions = 0;
  int registered = 0;
  int forgotten = 0;
  String id = 'token-1';

  final _registrations = StreamController<String>.broadcast();
  final _opened = StreamController<Map<String, Object?>>();

  void replaceId(String next) => _registrations.add(id = next);

  void tap(Map<String, Object?> data) => _opened.add(data);

  @override
  Future<PushAccess> access({required bool ask}) async {
    if (ask && current != PushAccess.allowed) {
      questions++;
      current = answer;
    }

    return current;
  }

  @override
  Future<void> register() async {
    registered++;
    _registrations.add(id);
  }

  @override
  Stream<String> get registrations => _registrations.stream;

  @override
  Future<void> forget() async => forgotten++;

  @override
  Stream<Map<String, Object?>> get opened => _opened.stream;

  @override
  String get platform => 'android';
}
