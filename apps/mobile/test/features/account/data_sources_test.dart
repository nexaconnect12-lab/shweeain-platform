import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shweeain_mobile/core/api/api_client.dart';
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

  test('an address service that does not answer is not shown as an unknown postal code', () async {
    final l10n = await stringsFor(const Locale('en'));
    const error = ApiException(ApiFailure.server, code: 'location.address_service_unavailable');
    expect(PostLabels.error(l10n, error), l10n.postalUnavailable);
  });
}
