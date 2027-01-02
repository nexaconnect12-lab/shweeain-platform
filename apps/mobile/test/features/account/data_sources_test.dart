import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shweeain_mobile/core/api/api_client.dart';
import 'package:shweeain_mobile/core/share/share_links.dart';
import 'package:shweeain_mobile/core/share/web_page.dart';
import 'package:shweeain_mobile/features/account/account_page.dart';
import 'package:shweeain_mobile/features/post/ui/post_labels.dart';

import '../../helpers/fake_api.dart';
import '../../helpers/test_app.dart';

void main() {
  for (final locale in const [Locale('en'), Locale('my')]) {
    testWidgets('the account tab names the data sources and the licence address (${locale.languageCode})', (
      tester,
    ) async {
      await pumpApp(tester, locale: locale, api: FakeApi(), size: const Size(400, 2000));
      final l10n = await stringsFor(locale);
      await tester.tap(find.text(l10n.accountTitle).last);
      await tester.pumpAndSettle();

      expect(find.text(l10n.dataSourcesTitle), findsOneWidget);
      expect(find.textContaining(openDataLicence), findsOneWidget);
      expect(
        l10n.dataSourcesNotice,
        allOf(contains('LTA'), contains('OneMap'), contains('Singapore Open Data Licence')),
      );
    });
  }

  for (final locale in const [Locale('en'), Locale('my')]) {
    testWidgets('the account tab opens the privacy notice and the terms without signing in (${locale.languageCode})', (
      tester,
    ) async {
      final opened = <Uri>[];
      var works = true;
      await pumpApp(
        tester,
        locale: locale,
        api: FakeApi(),
        size: const Size(400, 2000),
        overrides: [
          shareLinksProvider.overrideWithValue(ShareLinks(webBaseUrl: Uri.parse('https://www.example/'))),
          openWebPageProvider.overrideWithValue((page) async {
            opened.add(page);
            return works;
          }),
        ],
      );
      final l10n = await stringsFor(locale);
      await tester.tap(find.text(l10n.accountTitle).last);
      await tester.pumpAndSettle();
      await tester.tap(find.text(l10n.privacyNoticeTitle));
      await tester.pumpAndSettle();
      final address = 'https://www.example/${locale.languageCode}/privacy';
      expect(opened, [Uri.parse(address)]);
      expect(find.text(address), findsNothing);

      await tester.tap(find.text(l10n.termsTitle));
      await tester.pumpAndSettle();
      expect(opened.last, Uri.parse('https://www.example/${locale.languageCode}/terms'));

      await tester.tap(find.text(l10n.helpTitle));
      await tester.pumpAndSettle();
      expect(opened.last, Uri.parse('https://www.example/${locale.languageCode}/help'));

      works = false;
      await tester.tap(find.text(l10n.privacyNoticeTitle));
      await tester.pump();
      expect(find.text(address), findsOneWidget);
    });
  }

  test('a page is handed to the device, and a device without a browser is not an error', () async {
    final page = Uri.parse('https://www.example/en/privacy');
    final messenger = TestWidgetsFlutterBinding.ensureInitialized().defaultBinaryMessenger;
    addTearDown(() => messenger.setMockMethodCallHandler(webPageChannel, null));
    messenger.setMockMethodCallHandler(
      webPageChannel,
      (call) async => call.method == 'open' && call.arguments == '$page',
    );
    expect(await openWebPage(page), isTrue);
    for (final error in [PlatformException(code: 'x'), MissingPluginException()]) {
      messenger.setMockMethodCallHandler(webPageChannel, (_) async => throw error);
      expect(await openWebPage(page), isFalse, reason: '$error');
    }
  });

  test('an address service that does not answer is not shown as an unknown postal code', () async {
    final l10n = await stringsFor(const Locale('en'));
    const error = ApiException(ApiFailure.server, code: 'location.address_service_unavailable');
    expect(PostLabels.error(l10n, error), l10n.postalUnavailable);
  });
}
