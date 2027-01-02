import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shweeain_mobile/core/routing/app_routes.dart';
import 'package:shweeain_mobile/core/api/api_client.dart';
import 'package:shweeain_mobile/core/api/api_config.dart';
import 'package:shweeain_mobile/features/notifications/ui/inbox_page.dart';
import 'package:shweeain_mobile/features/reports/data/report_repository.dart';
import 'package:shweeain_mobile/features/reports/ui/report_sheet.dart';
import 'package:shweeain_mobile/l10n/generated/app_localizations_en.dart';
import 'package:shweeain_mobile/l10n/generated/app_localizations_my.dart';

import '../../helpers/fake_api.dart';
import '../../helpers/fake_auth.dart';
import '../../helpers/test_app.dart';

/// Reporting listings and room requests, and moderation notices in the inbox (Phase 20).
void main() {
  group('repository', () {
    late List<http.Request> seen;
    HttpReportRepository repository(http.Response Function() answer) {
      seen = [];
      final client = MockClient((request) async {
        seen.add(request);
        return answer();
      });
      return HttpReportRepository(
        ApiClient(
          client,
          config: ApiConfig(apiBaseUrl: Uri.parse('https://api.test/')),
          tokens: ({bool forceRefresh = false}) async => 'token-1',
        ),
      );
    }

    test('posts the reason and trimmed details with the bearer token; 202 without a body succeeds', () async {
      final repo = repository(() => http.Response('', 202));
      await repo.report(
        ReportSubject.listing,
        listingId(1),
        reason: AdReportReason.wrongInformation,
        details: '  Wrong price.  ',
      );

      final request = seen.single;
      expect(request.method, 'POST');
      expect(request.url.path, '/reports/v1/listings/${listingId(1)}');
      expect(request.headers['Authorization'], 'Bearer token-1');
      expect(jsonDecode(request.body), {'reason': 'wrong_information', 'details': 'Wrong price.'});
    });

    test('room requests go to the wanted endpoint; empty details are left out', () async {
      final repo = repository(() => http.Response('', 202));
      await repo.report(
        ReportSubject.wantedRequest,
        listingId(2),
        reason: AdReportReason.alreadyRented,
        details: '   ',
      );
      expect(seen.single.url.path, '/reports/v1/wanted/${listingId(2)}');
      expect(jsonDecode(seen.single.body), {'reason': 'already_rented'});
    });

    test('every reason has its wire code', () {
      expect(
        [for (final r in AdReportReason.values) r.wire],
        ['scam', 'danger', 'wrong_information', 'already_rented', 'offensive', 'discriminatory', 'other'],
      );
    });

    test('a refusal keeps its problem code', () async {
      final repo = repository(() => http.Response(jsonEncode({'status': 429, 'code': 'report.daily_limit'}), 429));
      await expectLater(
        repo.report(ReportSubject.listing, listingId(1), reason: AdReportReason.scam),
        throwsA(isA<ApiException>().having((e) => e.code, 'code', 'report.daily_limit')),
      );
    });

    test('an ID that is not a UUID is refused before any request', () async {
      final repo = repository(() => http.Response('', 202));
      await expectLater(
        repo.report(ReportSubject.listing, '../admin', reason: AdReportReason.other),
        throwsA(isA<ApiException>().having((e) => e.failure, 'failure', ApiFailure.invalid)),
      );
      expect(seen, isEmpty);
    });
  });

  test('every refusal reads as a friendly message', () {
    final l10n = AppLocalizationsEn();
    String message(ApiFailure failure, [String? code]) => reportError(l10n, ApiException(failure, code: code));
    expect(message(ApiFailure.forbidden, 'report.email_unverified'), l10n.reportErrorUnverified);
    expect(message(ApiFailure.forbidden, 'report.own_content'), l10n.reportErrorOwnContent);
    expect(message(ApiFailure.forbidden, 'report.account_restricted'), l10n.reportErrorRestricted);
    expect(message(ApiFailure.notFound, 'report.subject_not_found'), l10n.reportErrorNotFound);
    expect(message(ApiFailure.rateLimited, 'report.daily_limit'), l10n.reportErrorDailyLimit);
    expect(message(ApiFailure.rateLimited), l10n.reportErrorTooFast);
    expect(message(ApiFailure.invalid, 'report.details_too_long'), l10n.reportErrorTooLong);
    expect(message(ApiFailure.invalid, 'report.details_invalid_characters'), l10n.reportErrorCharacters);
    expect(message(ApiFailure.offline), l10n.errorOfflineMessage);
    expect(message(ApiFailure.server), l10n.reportErrorFailed);
    expect(message(ApiFailure.forbidden, 'report.something_new'), l10n.reportErrorFailed);
  });

  test('details are limited in UTF-16 code units, as the server counts, without splitting a letter', () {
    const limit = Utf16LengthLimit(5);
    TextEditingValue apply(String text) => limit.formatEditUpdate(TextEditingValue.empty, TextEditingValue(text: text));
    expect(apply('abcde').text, 'abcde');
    expect(apply('abcdefg').text, 'abcde');
    // "ကို" is three code units and one visible letter: it is kept whole or not at all.
    expect(apply('abcကို').text, 'abc');
    expect(apply('abကို').text, 'abကို');
  });

  group('reporting an ad', () {
    Future<FakeApi> openDetail(WidgetTester tester, {bool signedIn = true}) async {
      final api = FakeApi(listings: [syntheticItem(1)], details: {listingId(1): syntheticDetail(1)});
      await pumpApp(
        tester,
        api: api,
        size: const Size(400, 1600),
        tokenStore: MemoryTokenStore(refreshToken: signedIn ? 'stored' : null),
      );
      await tester.tap(find.byType(Card).first);
      await tester.pumpAndSettle();
      return api;
    }

    Future<void> tapAndSettle(WidgetTester tester, Finder finder) async {
      await tester.tap(finder);
      await tester.pumpAndSettle();
    }

    Finder send() => find.widgetWithText(FilledButton, 'Send report');

    testWidgets('signed out, the sheet asks to sign in and sends nothing', (tester) async {
      final api = await openDetail(tester, signedIn: false);
      await tapAndSettle(tester, find.byTooltip('Report this ad'));
      expect(find.text('Sign in to report an ad.'), findsOneWidget);
      expect(find.widgetWithText(FilledButton, 'Sign in'), findsOneWidget);
      expect(api.requests.where((r) => r.url.path.startsWith('/reports/')), isEmpty);
    });

    testWidgets('a reason is required; details are optional and counted; sending thanks the person', (tester) async {
      final api = await openDetail(tester);
      await tapAndSettle(tester, find.byTooltip('Report this ad'));
      expect(find.text('Why are you reporting this ad?'), findsOneWidget);
      for (final label in [
        'Scam or fraud',
        'Wrong information',
        'Already rented',
        'Offensive',
        'Discriminatory',
        'Something else',
      ]) {
        expect(find.text(label), findsOneWidget);
      }

      expect(tester.widget<FilledButton>(send()).onPressed, isNull);
      expect(find.text('0/500'), findsOneWidget);

      await tapAndSettle(tester, find.text('Wrong information'));
      await tester.enterText(find.byType(TextField), 'The price is different.');
      await tester.pumpAndSettle();
      expect(find.text('23/500'), findsOneWidget);

      await tapAndSettle(tester, send());
      final (path, body) = api.reports.sent.single;
      expect(path, '/reports/v1/listings/${listingId(1)}');
      expect(body, {'reason': 'wrong_information', 'details': 'The price is different.'});
      expect(find.text('Why are you reporting this ad?'), findsNothing);
      expect(find.text('Thank you. Our team will review this ad.'), findsOneWidget);
    });

    testWidgets('reporting again is accepted the same way and the same thanks are shown', (tester) async {
      final api = await openDetail(tester);
      for (var i = 0; i < 2; i++) {
        await tapAndSettle(tester, find.byTooltip('Report this ad'));
        await tapAndSettle(tester, find.text('Scam or fraud'));
        await tapAndSettle(tester, send());
        expect(find.text('Thank you. Our team will review this ad.'), findsOneWidget);
        // Let the message go before the next round.
        await tester.pump(const Duration(seconds: 10));
        await tester.pumpAndSettle();
        expect(find.text('Thank you. Our team will review this ad.'), findsNothing);
      }

      expect(api.reports.sent.map((s) => s.$2), [
        {'reason': 'scam'},
        {'reason': 'scam'},
      ]);
    });

    testWidgets('a refusal is explained in the sheet, which stays open with the choice kept', (tester) async {
      final api = await openDetail(tester);
      api.reports.refuseNext = (429, 'report.daily_limit');
      await tapAndSettle(tester, find.byTooltip('Report this ad'));
      await tapAndSettle(tester, find.text('Offensive'));
      await tapAndSettle(tester, send());
      expect(find.text('You have sent the most reports allowed today. Try again tomorrow.'), findsOneWidget);
      expect(find.text('Thank you. Our team will review this ad.'), findsNothing);
      expect(api.reports.sent, isEmpty);

      api.reports.refuseNext = (403, 'report.own_content');
      await tapAndSettle(tester, send());
      expect(find.text('You cannot report your own ad.'), findsOneWidget);

      api.reports.refuseNext = (429, null);
      await tapAndSettle(tester, send());
      expect(find.text('Too many attempts in a short time. Wait a moment, then try again.'), findsOneWidget);

      api.reports.refuseNext = (403, 'report.email_unverified');
      await tapAndSettle(tester, send());
      expect(find.text('Verify your email address before reporting an ad.'), findsOneWidget);

      await tapAndSettle(tester, send());
      expect(api.reports.sent.single.$2, {'reason': 'offensive'});
    });

    testWidgets('someone else\'s room request can be reported; one\'s own cannot', (tester) async {
      final api = FakeApi(listings: [syntheticItem(1)], details: {listingId(1): syntheticDetail(1)});
      final other = api.wanted.add();
      api.wanted.add(mine: true, description: 'My own request.');
      await pumpApp(
        tester,
        api: api,
        start: AppRoutes.search,
        size: const Size(400, 1600),
        tokenStore: MemoryTokenStore(refreshToken: 'stored'),
      );
      await tapAndSettle(tester, find.byTooltip('Room requests'));

      await tapAndSettle(tester, find.text('My own request.').first);
      expect(find.byTooltip('Report this ad'), findsNothing);
      await tester.pageBack();
      await tester.pumpAndSettle();

      await tapAndSettle(tester, find.text('Quiet nurse looking for a common room.').first);
      await tapAndSettle(tester, find.byTooltip('Report this ad'));
      await tapAndSettle(tester, find.text('Discriminatory'));
      await tapAndSettle(tester, send());
      final (path, body) = api.reports.sent.single;
      expect(path, '/reports/v1/wanted/$other');
      expect(body, {'reason': 'discriminatory'});
      expect(find.text('Thank you. Our team will review this ad.'), findsOneWidget);
    });

    testWidgets('an ad that is no longer shown can be reported; the server says to whom it is not possible', (
      tester,
    ) async {
      final api = FakeApi(listings: [syntheticItem(1)])..gone.add(listingId(1));
      await pumpApp(
        tester,
        api: api,
        size: const Size(400, 1000),
        tokenStore: MemoryTokenStore(refreshToken: 'stored'),
      );
      await tapAndSettle(tester, find.byType(Card).first);
      expect(find.text('This room is no longer available'), findsOneWidget);
      await tapAndSettle(tester, find.byTooltip('Report this ad'));
      await tapAndSettle(tester, find.text('Scam or fraud'));

      api.reports.refuseNext = (404, 'report.subject_not_found');
      await tapAndSettle(tester, send());
      expect(find.textContaining('You can report it only if you wrote about it'), findsOneWidget);

      await tapAndSettle(tester, send());
      expect(api.reports.sent.single.$1, '/reports/v1/listings/${listingId(1)}');
      expect(find.text('Thank you. Our team will review this ad.'), findsOneWidget);
    });

    for (final locale in const [Locale('en'), Locale('my')]) {
      for (final mode in const [ThemeMode.light, ThemeMode.dark]) {
        testWidgets('the sheet meets the accessibility guidelines: ${locale.languageCode} ${mode.name}', (
          tester,
        ) async {
          final handle = tester.ensureSemantics();
          final api = FakeApi(listings: [syntheticItem(1)], details: {listingId(1): syntheticDetail(1)});
          await pumpApp(
            tester,
            api: api,
            locale: locale,
            themeMode: mode,
            size: const Size(400, 1000),
            tokenStore: MemoryTokenStore(refreshToken: 'stored'),
          );
          final l10n = await stringsFor(locale);
          await tapAndSettle(tester, find.byType(Card).first);
          await tapAndSettle(tester, find.byTooltip(l10n.reportAction));
          await tapAndSettle(tester, find.text(l10n.reportReasonScam));
          expect(tester.takeException(), isNull);
          await expectLater(tester, meetsGuideline(androidTapTargetGuideline));
          await expectLater(tester, meetsGuideline(labeledTapTargetGuideline));
          await expectLater(tester, meetsGuideline(textContrastGuideline));
          handle.dispose();
        });
      }
    }

    testWidgets('Myanmar at 200% text size still fits the sheet', (tester) async {
      // On a room request: the listing detail's bottom bar is not part of this check.
      final api = FakeApi(listings: [syntheticItem(1)], details: {listingId(1): syntheticDetail(1)});
      api.wanted.add();
      await pumpApp(
        tester,
        api: api,
        start: AppRoutes.search,
        locale: const Locale('my'),
        tokenStore: MemoryTokenStore(refreshToken: 'stored'),
      );
      final l10n = await stringsFor(const Locale('my'));
      await tapAndSettle(tester, find.byTooltip(l10n.wantedBrowseTitle));
      await tapAndSettle(tester, find.text('Quiet nurse looking for a common room.').first);
      // Larger text from here on (at 200% the list puts the request below the test screen).
      tester.platformDispatcher.textScaleFactorTestValue = 2;
      await tester.pumpAndSettle();
      await tapAndSettle(tester, find.byTooltip(l10n.reportAction));
      expect(tester.takeException(), isNull);
      final sheet = find.descendant(of: find.byType(ReportSheet), matching: find.byType(Scrollable)).first;
      // Everything is reachable by scrolling the sheet: the last reason, then the send button.
      await tester.scrollUntilVisible(find.text(l10n.reportReasonOther), 100, scrollable: sheet);
      await tapAndSettle(tester, find.text(l10n.reportReasonOther));
      await tester.scrollUntilVisible(find.text(l10n.reportSubmit), 100, scrollable: sheet);
      await tapAndSettle(tester, find.text(l10n.reportSubmit));
      expect(api.reports.sent.single.$2, {'reason': 'other'});
      expect(tester.takeException(), isNull);
    });
  });

  group('moderation notices', () {
    Future<FakeApi> openInbox(WidgetTester tester, void Function(FakeAlertsServer alerts) add, {Locale? locale}) async {
      final api = FakeApi(listings: [syntheticItem(1)], details: {listingId(1): syntheticDetail(1)});
      add(api.alerts);
      await pumpApp(
        tester,
        api: api,
        locale: locale ?? const Locale('en'),
        size: const Size(400, 1600),
        tokenStore: MemoryTokenStore(refreshToken: 'stored'),
      );
      await tester.tap(find.byType(InboxBell));
      await tester.pumpAndSettle();
      return api;
    }

    testWidgets('a rejected listing and a removed request read in words; unknown reasons read "other"', (tester) async {
      await openInbox(
        tester,
        (alerts) => alerts
          ..addInbox('moderation_notice', {
            'subjectKind': 'listing',
            'listingId': listingId(3),
            'decision': 'rejected',
            'reason': 'misleading',
          })
          ..addInbox('moderation_notice', {
            'subjectKind': 'wanted_request',
            'requestId': listingId(4),
            'decision': 'removed',
            'reason': 'a_reason_from_the_future',
          })
          ..addInbox('moderation_notice', {
            'subjectKind': 'listing',
            'listingId': listingId(5),
            'decision': 'removed',
            'reason': 'poor_quality',
          })
          ..addInbox('moderation_notice', {
            'subjectKind': 'wanted_request',
            'requestId': listingId(6),
            'decision': 'rejected',
            'reason': 'already_rented',
          }),
      );

      expect(find.text('Your listing was not approved'), findsOneWidget);
      expect(find.textContaining('Reason: misleading information. Edit it and submit again.'), findsOneWidget);
      expect(find.text('Your room request was removed'), findsOneWidget);
      expect(find.textContaining('Reason: other.'), findsOneWidget);
      expect(find.text('Your listing was removed'), findsOneWidget);
      expect(find.textContaining('Reason: poor quality.'), findsOneWidget);
      expect(find.text('Your room request was not approved'), findsOneWidget);
      expect(find.textContaining('Reason: already rented. Edit it and submit again.'), findsOneWidget);
    });

    testWidgets('a notice about a listing opens My ads, one about a request My room requests', (tester) async {
      final api = await openInbox(
        tester,
        (alerts) => alerts
          ..addInbox('moderation_notice', {
            'subjectKind': 'listing',
            'listingId': listingId(3),
            'decision': 'removed',
            'reason': 'scam',
          })
          ..addInbox('moderation_notice', {
            'subjectKind': 'wanted_request',
            'requestId': listingId(4),
            'decision': 'rejected',
            'reason': 'duplicate',
          }),
      );

      await tester.tap(find.text('Your listing was removed'));
      await tester.pumpAndSettle();
      expect(find.text('My ads'), findsWidgets);
      expect(api.requests.any((r) => r.method == 'POST' && r.url.path.endsWith('/read')), isTrue);

      await tester.pageBack();
      await tester.pumpAndSettle();
      await tester.tap(find.text('Your room request was not approved'));
      await tester.pumpAndSettle();
      expect(find.text('My room requests'), findsWidgets);
    });

    testWidgets('notices read in Myanmar', (tester) async {
      final my = AppLocalizationsMy();
      await openInbox(
        tester,
        locale: const Locale('my'),
        (alerts) => alerts.addInbox('moderation_notice', {
          'subjectKind': 'listing',
          'listingId': listingId(3),
          'decision': 'rejected',
          'reason': 'discriminatory',
        }),
      );
      expect(find.text(my.inboxModerationListingRejectedTitle), findsOneWidget);
      expect(find.textContaining(my.inboxModerationRejectedMessage(my.moderationReasonDiscriminatory)), findsOneWidget);
      expect(tester.takeException(), isNull);
    });

    test('every reason code has words in both languages, and unknown codes read "other"', () {
      for (final l10n in [AppLocalizationsEn(), AppLocalizationsMy()]) {
        final words = {
          for (final code in [
            'misleading',
            'prohibited',
            'duplicate',
            'discriminatory',
            'scam',
            'poor_quality',
            'already_rented',
          ])
            moderationReason(l10n, code),
        };
        expect(words, hasLength(7));
        expect(words, isNot(contains(l10n.moderationReasonOther)));
        expect(moderationReason(l10n, 'other'), l10n.moderationReasonOther);
        expect(moderationReason(l10n, null), l10n.moderationReasonOther);
        expect(moderationReason(l10n, 'unknown'), l10n.moderationReasonOther);
      }
    });
  });
}
