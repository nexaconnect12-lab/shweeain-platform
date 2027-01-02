import 'package:flutter_riverpod/misc.dart' show Override;
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shweeain_mobile/core/api/api_client.dart';
import 'package:shweeain_mobile/core/api/api_config.dart';
import 'package:shweeain_mobile/core/auth/authenticator.dart';
import 'package:shweeain_mobile/core/share/web_page.dart';
import 'package:shweeain_mobile/core/widgets/verification_badge.dart';
import 'package:shweeain_mobile/features/advertiser/data/advertiser_models.dart';
import 'package:shweeain_mobile/features/advertiser/data/advertiser_repository.dart';
import 'package:shweeain_mobile/features/advertiser/ui/advertiser_type_page.dart';
import 'package:shweeain_mobile/features/search/data/search_models.dart';
import 'package:shweeain_mobile/features/search/ui/listing_detail_page.dart';

import '../../helpers/fake_api.dart';
import '../../helpers/fake_auth.dart';
import '../../helpers/test_app.dart';

Map<String, Object?> _phone({bool verified = false, bool show = true, bool canVerify = true}) => {
  'id': '00000000-0000-7000-8000-000000000099',
  'kind': 'phone',
  'value': '+6591234567',
  'showOnListings': show,
  'verified': verified,
  'canVerify': canVerify,
};

void main() {
  /// Opens the Account tab, signed in (a stored session) unless [signedIn] is false.
  Future<FakeApi> openAccount(
    WidgetTester tester, {
    bool signedIn = true,
    FakeAuthenticator? authenticator,
    Locale locale = const Locale('en'),
    List<Override> overrides = const [],
  }) async {
    final api = FakeApi();
    await pumpApp(
      tester,
      api: api,
      locale: locale,
      size: const Size(400, 1600),
      tokenStore: MemoryTokenStore(refreshToken: signedIn ? 'stored' : null),
      authenticator: authenticator,
      overrides: overrides,
    );
    await tester.tap(find.text('Account').last);
    await tester.pumpAndSettle();
    return api;
  }

  Future<void> openAdvertiser(WidgetTester tester) async {
    await tester.tap(find.text('Advertiser profile'));
    await tester.pumpAndSettle();
  }

  group('sign-in on the Account tab', () {
    testWidgets('signed out it explains why to sign in, and signing in shows the advertiser profile', (tester) async {
      final authenticator = FakeAuthenticator();
      await openAccount(tester, signedIn: false, authenticator: authenticator);
      expect(find.text('Sign in to TohEain'), findsOneWidget);
      expect(find.text('Advertiser profile'), findsNothing);

      await tester.tap(find.widgetWithText(FilledButton, 'Sign in'));
      await tester.pumpAndSettle();

      expect(authenticator.signIns, 1);
      expect(find.text('You are signed in'), findsOneWidget);
      expect(find.text('Advertiser profile'), findsOneWidget);
    });

    testWidgets('signing out asks first, then ends the session', (tester) async {
      final authenticator = FakeAuthenticator();
      await openAccount(tester, authenticator: authenticator);
      await tester.tap(find.text('Sign out'));
      await tester.pumpAndSettle();
      expect(find.text('Sign out?'), findsOneWidget);

      await tester.tap(find.widgetWithText(TextButton, 'Sign out'));
      await tester.pumpAndSettle();

      expect(find.text('Sign in to TohEain'), findsOneWidget);
    });

    testWidgets('a session that ended says so', (tester) async {
      final authenticator = FakeAuthenticator()..failRefresh = AuthFailure.sessionEnded;
      await openAccount(tester, authenticator: authenticator);

      // The first signed-in request (the unread count on the Search tab, Phase 16) finds the session ended.
      expect(find.text('You were signed out. Sign in again to continue.'), findsOneWidget);
      expect(find.text('Advertiser profile'), findsNothing);
    });
  });

  group('advertiser onboarding', () {
    testWidgets('an agent must give a CEA number in the right format, shown as declared', (tester) async {
      final api = await openAccount(tester);
      await openAdvertiser(tester);
      expect(find.text('Who is advertising?'), findsOneWidget);

      await tester.tap(find.text('Property agent'));
      await tester.pumpAndSettle();
      await tester.enterText(find.byType(TextField), '12345');
      await tester.tap(find.text('Save'));
      await tester.pumpAndSettle();
      expect(find.text('Enter a number like R123456A or L1234567A.'), findsOneWidget);
      expect(api.profile.advertiserType, isNull);

      await tester.enterText(find.byType(TextField), 'r123 456a');
      await tester.tap(find.text('Save'));
      await tester.pumpAndSettle();

      expect(api.profile.advertiserType, 'agent');
      expect(api.profile.ceaNumber, 'R123456A');
      expect(find.text('CEA R123456A (declared by the agent)'), findsOneWidget);
      expect(find.text('Before you post'), findsOneWidget);
      expect(api.profile.tokensSeen, everyElement('access-1'));
    });

    testWidgets('accepting the current declarations makes the profile ready', (tester) async {
      final api = await openAccount(tester);
      api.profile.advertiserType = 'owner';
      await openAdvertiser(tester);

      await tester.tap(find.text('Read and accept'));
      await tester.pumpAndSettle();
      expect(find.text('I own this place or may rent it out.'), findsOneWidget);
      final accept = find.widgetWithText(FilledButton, 'Accept');
      expect(tester.widget<FilledButton>(accept).onPressed, isNull);

      await tester.tap(find.text('I have read these statements and they are true.'));
      await tester.pumpAndSettle();
      await tester.tap(accept);
      await tester.pumpAndSettle();

      expect(api.profile.acceptedVersion, 1);
      expect(find.text('Ready to post'), findsOneWidget);
    });

    testWidgets('a new declaration version asks for acceptance again', (tester) async {
      final api = await openAccount(tester);
      api.profile
        ..advertiserType = 'owner'
        ..acceptedVersion = 1
        ..declarationsVersion = 2;
      await openAdvertiser(tester);
      expect(find.text('The declarations have changed. Read and accept the new version.'), findsOneWidget);
      expect(find.text('Before you post'), findsOneWidget);
    });

    testWidgets('a contact is added and verified with the code, and the badge appears', (tester) async {
      final api = await openAccount(tester);
      api.profile.advertiserType = 'owner';
      await openAdvertiser(tester);
      expect(find.byType(VerificationBadge), findsNothing);

      await tester.tap(find.text('Add contact'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('WhatsApp'));
      await tester.enterText(find.byType(TextField), '9123 4567');
      await tester.pumpAndSettle();
      await tester.tap(find.text('Save'));
      await tester.pumpAndSettle();
      expect(find.text('WhatsApp  +6591234567'), findsOneWidget);

      await tester.tap(find.text('Verify'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Send code'));
      await tester.pumpAndSettle();
      expect(find.textContaining('Code sent.'), findsOneWidget);

      await tester.enterText(find.byType(TextField), '000000');
      await tester.pump();
      await tester.tap(find.text('Confirm'));
      await tester.pumpAndSettle();
      expect(find.text('That code is not right.'), findsOneWidget);

      await tester.enterText(find.byType(TextField), api.profile.lastCode!);
      await tester.pump();
      await tester.tap(find.text('Confirm'));
      await tester.pumpAndSettle();

      expect(find.text('Contact number confirmed'), findsWidgets);
      expect(
        find.text('Your ads show this badge when they offer a contact that you confirmed and show.'),
        findsOneWidget,
      );
      expect(find.byType(VerificationBadge), findsWidgets);
      expect(find.text('Verify'), findsNothing);
    });

    testWidgets('a WhatsApp number is confirmed by a message to us', (tester) async {
      final opened = <Uri>[];
      final api = await openAccount(
        tester,
        overrides: [
          openWebPageProvider.overrideWithValue((page) async {
            opened.add(page);
            return true;
          }),
        ],
      );
      api.profile
        ..advertiserType = 'owner'
        ..codesUnavailable = true
        ..whatsAppChecks = true;
      await openAdvertiser(tester);
      expect(find.textContaining('after you confirm it with a message to us'), findsOneWidget);
      await tester.tap(find.text('Add contact'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('WhatsApp'));
      await tester.enterText(find.byType(TextField), '9123 4567');
      await tester.pumpAndSettle();
      await tester.tap(find.text('Save'));
      await tester.pumpAndSettle();

      // Straight on to confirming it.
      expect(find.textContaining('Send us a WhatsApp message from +6591234567'), findsOneWidget);
      await tester.tap(find.text('Confirm on WhatsApp'));
      await tester.pumpAndSettle();
      expect(opened.single.path, '/6580000000');
      expect(opened.single.queryParameters['text'], contains('135790'));
      expect(find.text('Waiting for your message...'), findsOneWidget);

      await tester.tap(find.text('I have sent it'));
      await tester.pumpAndSettle();
      expect(find.textContaining('has not arrived yet'), findsOneWidget);

      api.profile.whatsAppArrives();
      await tester.pump(const Duration(seconds: 3));
      await tester.pumpAndSettle();
      expect(find.text('Contact verified'), findsOneWidget);
      expect(find.text('Contact number confirmed'), findsWidgets);
      expect(find.text('Verify'), findsNothing);
    });

    testWidgets('a confirmed e-mail address or a hidden contact earns no badge for the ads', (tester) async {
      final api = await openAccount(tester);
      api.profile
        ..advertiserType = 'owner'
        ..emailVerified = true
        ..contacts.add(_phone(verified: true, show: false));
      await openAdvertiser(tester);

      expect(find.text('Email verified'), findsOneWidget);
      expect(find.text('Contact number confirmed'), findsNothing);
      expect(find.textContaining('Tenants see a contact only after you confirm it'), findsOneWidget);
    });

    testWidgets('while numbers cannot be checked the page says that tenants do not see them', (tester) async {
      final api = await openAccount(tester);
      api.profile
        ..advertiserType = 'owner'
        ..codesUnavailable = true
        ..contacts.add(_phone(canVerify: false));
      await openAdvertiser(tester);

      expect(find.textContaining('We cannot check phone numbers yet'), findsOneWidget);
      expect(find.text('Verify'), findsNothing);
    });

    testWidgets('without a code provider the page says codes cannot be sent', (tester) async {
      final api = await openAccount(tester);
      api.profile
        ..advertiserType = 'owner'
        ..codesUnavailable = true
        ..contacts.add(_phone());
      await openAdvertiser(tester);
      await tester.tap(find.text('Verify'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Send code'));
      await tester.pumpAndSettle();

      expect(find.text('Codes cannot be sent at the moment. Try again later.'), findsOneWidget);
    });

    testWidgets('the onboarding reads well in Myanmar at double text size', (tester) async {
      final api = FakeApi()..profile.advertiserType = 'agent';
      api.profile.ceaNumber = 'R123456A';
      await pumpApp(
        tester,
        api: api,
        locale: const Locale('my'),
        textScale: 2,
        size: const Size(400, 900),
        tokenStore: MemoryTokenStore(refreshToken: 'stored'),
      );
      await tester.tap(find.text('အကောင့်').last);
      await tester.pumpAndSettle();
      await tester.ensureVisible(find.text('ကြော်ငြာရှင် ပရိုဖိုင်'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('ကြော်ငြာရှင် ပရိုဖိုင်'));
      await tester.pumpAndSettle();
      expect(tester.takeException(), isNull);
      expect(find.text('CEA R123456A (အေးဂျင့် ကိုယ်တိုင် ထုတ်ပြန်ချက်)'), findsOneWidget);
    });
  });

  group('advertiser data', () {
    HttpAdvertiserRepository repository(http.Response Function(http.Request) answer) => HttpAdvertiserRepository(
      ApiClient(
        MockClient((r) async => answer(r)),
        config: ApiConfig(apiBaseUrl: Uri.parse('https://api.test/')),
        tokens: ({bool forceRefresh = false}) async => 't',
      ),
    );

    test('no advertiser profile yet is null, not an error', () async {
      final repo = repository((_) => http.Response('{"code": "profile.advertiser_required"}', 404));
      expect(await repo.profile(), isNull);
    });

    test('an answer the app cannot read is a server failure', () async {
      final repo = repository((_) => http.Response('{"advertiserType": "landlord"}', 200));
      await expectLater(
        repo.profile(),
        throwsA(isA<ApiException>().having((e) => e.failure, 'failure', ApiFailure.server)),
      );
    });

    test('a contact ID that is not a UUID never reaches the path', () async {
      var calls = 0;
      final repo = repository((_) {
        calls++;
        return http.Response('{}', 200);
      });
      await expectLater(repo.removeContact('../advertiser'), throwsA(isA<ApiException>()));
      expect(calls, 0);
    });

    test('only agents send a CEA number', () async {
      final bodies = <String>[];
      final repo = repository((r) {
        bodies.add(r.body);
        return http.Response('{}', 400);
      });
      await expectLater(repo.setUp(AdvertiserType.owner, ceaNumber: 'R123456A'), throwsA(isA<ApiException>()));
      expect(bodies.single, '{"advertiserType":"owner"}');
    });

    test('the CEA format check matches the server', () {
      for (final valid in ['R123456A', 'L1234567Z']) {
        expect(AdvertiserTypePage.ceaPattern.hasMatch(valid), isTrue, reason: valid);
      }

      for (final invalid in ['R12345A', 'L123456A', 'X123456A', 'R123456']) {
        expect(AdvertiserTypePage.ceaPattern.hasMatch(invalid), isFalse, reason: invalid);
      }

      expect(AdvertiserTypePage.normalizeCea(' r123 456a '), 'R123456A');
    });
  });

  group('listing detail', () {
    testWidgets('shows who posted it and an agent CEA number as declared', (tester) async {
      final api = FakeApi(
        listings: [syntheticItem(1)],
        details: {
          listingId(1): syntheticDetail(
            1,
            changes: {
              'advertiser': {
                'type': 'agent',
                'ceaNumber': 'R123456A',
                'ceaNumberStatus': 'declared',
                'contactVerified': true,
              },
            },
          ),
        },
      );
      await pumpApp(tester, api: api, size: const Size(400, 2400));
      await tester.tap(find.byType(Card).first);
      await tester.pumpAndSettle();

      expect(find.byType(ListingDetailPage), findsOneWidget);
      expect(find.text('Property agent'), findsOneWidget);
      expect(find.text('CEA R123456A (declared by the agent)'), findsOneWidget);
      expect(find.text('Contact number confirmed'), findsOneWidget);
      expect(find.textContaining('We did not check the person or the room.'), findsOneWidget);
    });

    test('an owner never shows a CEA number, and unknown advertiser data is left out', () {
      final owner = ListingAdvertiser.fromJson({'type': 'owner', 'ceaNumber': 'R123456A', 'contactVerified': false});
      expect(owner?.ceaNumber, isNull);
      expect(ListingAdvertiser.fromJson({'type': 'landlord', 'contactVerified': true}), isNull);
      expect(ListingAdvertiser.fromJson(null), isNull);
    });
  });
}
