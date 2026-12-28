import 'dart:async';

import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:shweeain_mobile/core/routing/app_routes.dart';
import 'package:shweeain_mobile/core/routing/link_source.dart';
import 'package:shweeain_mobile/core/share/share_links.dart';
import 'package:shweeain_mobile/features/search/ui/home_page.dart';
import 'package:shweeain_mobile/features/search/ui/listing_detail_page.dart';

import '../helpers/fake_api.dart';
import '../helpers/test_app.dart';

/// Room links to the website that the phone opens with the app (FR-SHR-01, T-39, K-132).
void main() {
  Uri link(int n, {String host = 'www.example'}) => Uri.parse('https://$host/my/listings/${listingId(n)}?fbclid=abc');

  Future<StreamController<Uri>> open(WidgetTester tester, {Uri? first}) async {
    final links = StreamController<Uri>();
    addTearDown(links.close);
    if (first != null) {
      links.add(first);
    }
    await pumpApp(
      tester,
      api: FakeApi(
        listings: [syntheticItem(1), syntheticItem(2)],
        details: {listingId(1): syntheticDetail(1), listingId(2): syntheticDetail(2)},
      ),
      size: const Size(400, 1600),
      start: AppRoutes.search,
      overrides: [
        openedLinksProvider.overrideWithValue(links.stream),
        shareLinksProvider.overrideWithValue(ShareLinks(webBaseUrl: Uri.parse('https://www.example/'))),
      ],
    );
    return links;
  }

  String shown(WidgetTester tester) => tester.widget<ListingDetailPage>(find.byType(ListingDetailPage)).id;

  testWidgets('a link that starts the app shows its room; back leads to the home page', (tester) async {
    await open(tester, first: link(1));
    expect(shown(tester), listingId(1));
    await tester.binding.handlePopRoute();
    await tester.pumpAndSettle();
    expect(find.byType(ListingDetailPage), findsNothing);
    expect(find.byType(HomePage), findsOneWidget);
  });

  testWidgets('links that arrive later replace the room shown, also from another tab', (tester) async {
    final links = await open(tester);
    expect(find.byType(HomePage), findsOneWidget);
    links.add(link(1));
    await tester.pumpAndSettle();
    expect(shown(tester), listingId(1));
    links.add(link(2));
    await tester.pumpAndSettle();
    expect(shown(tester), listingId(2));

    await tester.tap(find.text('Account'));
    await tester.pumpAndSettle();
    links.add(link(1));
    await tester.pumpAndSettle();
    expect(shown(tester), listingId(1));
  });

  testWidgets('any other link leaves the app where it is', (tester) async {
    final links = await open(tester);
    for (final other in [
      link(1, host: 'evil.example'),
      Uri.parse('https://www.example/my/listings/not-a-room'),
      Uri.parse('https://www.example/my/terms'),
      Uri.parse('shweeain:///account/data'),
    ]) {
      links.add(other);
      await tester.pumpAndSettle();
      expect(find.byType(HomePage), findsOneWidget, reason: '$other');
    }
  });

  group('from the phone', () {
    final messenger = TestWidgetsFlutterBinding.ensureInitialized().defaultBinaryMessenger;
    tearDown(() => messenger.setMockMethodCallHandler(linkChannel, null));

    test('the first link and later ones come once each', () async {
      final waiting = <String?>['https://www.example/a'];
      messenger.setMockMethodCallHandler(linkChannel, (_) async => waiting.isEmpty ? null : waiting.removeAt(0));
      final seen = <String>[];
      final links = openedLinks().listen((l) => seen.add('$l'));
      await pumpEventQueue();
      expect(seen, ['https://www.example/a']);

      waiting.add('https://www.example/b');
      await messenger.handlePlatformMessage(
        linkChannel.name,
        linkChannel.codec.encodeMethodCall(const MethodCall('arrived')),
        (_) {},
      );
      await pumpEventQueue();
      expect(seen, ['https://www.example/a', 'https://www.example/b']);
      await links.cancel();
    });

    test('a phone without the code, or a text that is no link, opens nothing', () async {
      expect(
        await openedLinks().timeout(const Duration(milliseconds: 50), onTimeout: (s) => s.close()).toList(),
        isEmpty,
      );
      messenger.setMockMethodCallHandler(linkChannel, (_) async => '::not a link::');
      expect(
        await openedLinks().timeout(const Duration(milliseconds: 50), onTimeout: (s) => s.close()).toList(),
        isEmpty,
      );
    });
  });
}
