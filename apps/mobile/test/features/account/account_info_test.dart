import 'dart:convert';

import 'package:flutter/widgets.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:shweeain_mobile/core/app_info/app_version.dart';
import 'package:shweeain_mobile/core/auth/authenticator.dart';

import '../../helpers/fake_auth.dart';
import '../../helpers/test_app.dart';

/// The account tab says which account is signed in and which version is installed.
void main() {
  String idToken(Map<String, Object?> claims) =>
      'e30.${base64Url.encode(utf8.encode(jsonEncode(claims))).replaceAll('=', '')}.x';

  Future<void> openAccount(
    WidgetTester tester, {
    String? token,
    bool signedIn = true,
    String? version,
    FakeAuthenticator? authenticator,
  }) async {
    tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(
      appInfoChannel,
      (call) async => call.method == 'version' ? version : null,
    );
    addTearDown(() => tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(appInfoChannel, null));
    await pumpApp(
      tester,
      size: const Size(400, 2400),
      authenticator: authenticator,
      tokenStore: MemoryTokenStore(refreshToken: signedIn ? 'stored' : null, idToken: token),
    );
    await tester.tap(find.text('Account').last);
    await tester.pumpAndSettle();
  }

  testWidgets('shows the address of the signed-in account and the installed version', (tester) async {
    await openAccount(tester, token: idToken({'sub': 'a', 'email': 'thiri@example.test'}), version: '1.0.0 (9)');
    expect(find.text('You are signed in'), findsOneWidget);
    expect(find.text('thiri@example.test'), findsOneWidget);
    expect(find.text('App version'), findsOneWidget);
    expect(find.text('1.0.0 (9)'), findsOneWidget);
  });

  testWidgets('an address changed on the sign-in pages is shown after the next refresh', (tester) async {
    final authenticator = FakeAuthenticator()..idToken = idToken({'sub': 'a', 'email': 'new@example.test'});
    await openAccount(tester, token: idToken({'sub': 'a', 'email': 'old@example.test'}), authenticator: authenticator);
    expect(find.text('new@example.test'), findsOneWidget);
    expect(find.text('old@example.test'), findsNothing);
  });

  testWidgets('signed out, no address is shown but the version is', (tester) async {
    await openAccount(tester, signedIn: false, version: '1.0.0 (9)');
    expect(find.textContaining('@'), findsNothing);
    expect(find.text('1.0.0 (9)'), findsOneWidget);
  });

  testWidgets('leads to the ads and room requests of this account', (tester) async {
    await openAccount(tester);
    expect(find.text('My room requests'), findsOneWidget);
    await tester.tap(find.text('My ads'));
    await tester.pumpAndSettle();
    expect(find.text('No ads yet'), findsOneWidget);
  });

  testWidgets('signed out, "My ads" is not offered', (tester) async {
    await openAccount(tester, signedIn: false);
    expect(find.text('My ads'), findsNothing);
  });

  testWidgets('leaves out what is not known', (tester) async {
    await openAccount(tester, token: 'unreadable');
    expect(find.text('You are signed in'), findsOneWidget);
    expect(find.byWidgetPredicate((w) => w is Text && (w.data ?? '').contains('null')), findsNothing);
    expect(find.text('App version'), findsNothing);
  });

  test('reads the address from an ID token only when it is there', () {
    expect(AppAuthAuthenticator.emailOf(idToken({'email': 'a@example.test'})), 'a@example.test');
    expect(AppAuthAuthenticator.emailOf(idToken({'sub': 'a'})), isNull);
    expect(AppAuthAuthenticator.emailOf('x'), isNull);
  });
}
