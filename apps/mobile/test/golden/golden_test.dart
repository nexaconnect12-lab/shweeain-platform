@Tags(['golden'])
library;

import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shweeain_mobile/core/routing/app_routes.dart';
import 'package:shweeain_mobile/core/widgets/price_label.dart';
import 'package:shweeain_mobile/features/search/data/search_filter.dart';

import '../helpers/fake_api.dart';
import '../helpers/fake_auth.dart';
import '../helpers/test_app.dart';

/// Screenshots of the gallery and the shell in both languages and themes
/// (NFR-I18N-01: Myanmar renders without clipping). Rendering differs between
/// operating systems: these images are made on Windows and CI skips the tag
/// (`--exclude-tags golden`). Update with `flutter test --update-goldens`.
void main() {
  setUpAll(loadAppFonts);

  Future<void> openGallery(WidgetTester tester, Locale locale) async {
    final l10n = await stringsFor(locale);
    await tester.tap(find.descendant(of: find.byType(NavigationBar), matching: find.text(l10n.tabAccount)));
    await tester.pumpAndSettle();
    await tester.tap(find.text(l10n.galleryTitle));
    await tester.pumpAndSettle();
  }

  for (final (locale, mode) in [
    (const Locale('en'), ThemeMode.light),
    (const Locale('my'), ThemeMode.light),
    (const Locale('my'), ThemeMode.dark),
  ]) {
    testWidgets('search results and detail $locale ${mode.name}', (tester) async {
      final api = FakeApi(
        listings: [
          syntheticItem(1),
          syntheticItem(
            2,
            changes: {
              'title': {'en': 'Synthetic shared room near the park', 'my': null},
              'arrangement': 'shared_room',
              'price': {'amount': '450.00', 'currency': 'SGD', 'basis': 'per_person', 'period': 'monthly'},
              'lease': {'availableFrom': '2027-02-01', 'minMonths': null, 'maxMonths': null, 'termsStated': false},
              'contactVerified': false,
              'nearestStation': null,
              'approximateLocation': {'lat': 1.38, 'lng': 103.87},
            },
          ),
        ],
        details: {listingId(1): syntheticDetail(1)},
      );
      await pumpApp(tester, api: api, locale: locale, themeMode: mode, size: const Size(412, 1400));
      final tag = '${locale.languageCode}_${mode.name}';
      await expectLater(find.byType(MaterialApp), matchesGoldenFile('goldens/search_$tag.png'));

      await tester.tap(find.byIcon(Icons.map_outlined));
      await tester.pumpAndSettle();
      await expectLater(find.byType(MaterialApp), matchesGoldenFile('goldens/map_$tag.png'));
      await tester.tap(find.text(r'S$801'));
      await tester.pumpAndSettle();
      await expectLater(find.byType(MaterialApp), matchesGoldenFile('goldens/map_card_$tag.png'));
      await tester.tap(find.byType(BackButton));
      await tester.pumpAndSettle();

      await tester.tap(find.byType(Card).first);
      await tester.pumpAndSettle();
      await tester.binding.setSurfaceSize(null);
      tester.view.physicalSize = const Size(412, 2200);
      await tester.pumpAndSettle();
      await expectLater(find.byType(MaterialApp), matchesGoldenFile('goldens/detail_$tag.png'));
    });
  }

  for (final (locale, mode) in [
    (const Locale('en'), ThemeMode.light),
    (const Locale('my'), ThemeMode.light),
    (const Locale('my'), ThemeMode.dark),
  ]) {
    testWidgets('home and place $locale ${mode.name}', (tester) async {
      final tag = '${locale.languageCode}_${mode.name}';
      final store = MemoryRecentSearchStore();
      await store.write([
        SearchFilter(
          stations: {const SelectedStation(id: 101, nameEn: 'Synthetic Harbourside', nameMy: 'ဆင်သက်တစ် ဆိပ်ကမ်းဘေး')},
          priceBasis: PriceBasis.perPerson,
          priceMax: 500,
        ),
        const SearchFilter(roomTypes: {'master'}),
      ]);
      await pumpApp(
        tester,
        api: FakeApi(listings: [syntheticItem(1), syntheticItem(2)]),
        locale: locale,
        themeMode: mode,
        size: const Size(412, 1100),
        start: AppRoutes.search,
        recentSearches: store,
      );
      await expectLater(find.byType(MaterialApp), matchesGoldenFile('goldens/home_$tag.png'));
      final l10n = await stringsFor(locale);
      await tester.tap(find.text(l10n.placeSearchLabel));
      await tester.pumpAndSettle();
      await expectLater(find.byType(MaterialApp), matchesGoldenFile('goldens/place_$tag.png'));
      await tester.tap(find.byType(ExpansionTile).first);
      await tester.pumpAndSettle();
      await expectLater(find.byType(MaterialApp), matchesGoldenFile('goldens/line_$tag.png'));
      await tester.tap(find.byType(CloseButton));
      await tester.pumpAndSettle();
      await tester.tap(find.byType(ListTile).last);
      await tester.pumpAndSettle();
      await tester.tap(find.text(l10n.searchFiltersActive(1)));
      await tester.pumpAndSettle();
      await expectLater(find.byType(MaterialApp), matchesGoldenFile('goldens/filters_$tag.png'));

      // The groups with several questions, opened and in use.
      tester.view.physicalSize = const Size(412, 2500) * tester.view.devicePixelRatio;
      await tester.pumpAndSettle();
      for (final title in [l10n.factBathroom, l10n.filterPeople, l10n.detailRules, l10n.filterAdvertiser]) {
        await tester.tap(find.text(title));
        await tester.pumpAndSettle();
      }

      await tester.tap(find.text(l10n.bathroomAttached));
      await tester.tap(find.widgetWithText(FilterChip, l10n.valueNotAllowed).first);
      await tester.tap(find.widgetWithText(ChoiceChip, l10n.valueNo));
      await tester.tap(find.text(l10n.filterHasPhotos));
      await tester.pumpAndSettle(const Duration(milliseconds: 500));
      await expectLater(find.byType(MaterialApp), matchesGoldenFile('goldens/filters_open_$tag.png'));
    });
  }

  for (final (locale, mode) in [
    (const Locale('en'), ThemeMode.light),
    (const Locale('my'), ThemeMode.light),
    (const Locale('my'), ThemeMode.dark),
  ]) {
    testWidgets('gallery $locale ${mode.name}', (tester) async {
      await pumpApp(tester, locale: locale, themeMode: mode, size: const Size(412, 3600));
      await openGallery(tester, locale);
      await expectLater(
        find.byType(MaterialApp),
        matchesGoldenFile('goldens/gallery_${locale.languageCode}_${mode.name}.png'),
      );
    });
  }

  for (final (locale, mode) in [(const Locale('en'), ThemeMode.light), (const Locale('my'), ThemeMode.dark)]) {
    testWidgets('empty pages $locale ${mode.name}', (tester) async {
      await pumpApp(
        tester,
        api: FakeApi(),
        locale: locale,
        themeMode: mode,
        size: const Size(412, 800),
        tokenStore: MemoryTokenStore(refreshToken: 'stored'),
      );
      final tag = '${locale.languageCode}_${mode.name}';
      await expectLater(find.byType(MaterialApp), matchesGoldenFile('goldens/empty_rooms_$tag.png'));
      for (final (name, route) in [
        ('saved', AppRoutes.saved),
        ('messages', AppRoutes.messages),
        ('wanted', AppRoutes.myWanted),
      ]) {
        GoRouter.of(tester.element(find.byType(Scaffold).first)).go(route);
        await tester.pumpAndSettle();
        await expectLater(find.byType(MaterialApp), matchesGoldenFile('goldens/empty_${name}_$tag.png'));
      }
    });
  }

  for (final (locale, mode) in [
    (const Locale('en'), ThemeMode.light),
    (const Locale('my'), ThemeMode.light),
    (const Locale('my'), ThemeMode.dark),
  ]) {
    testWidgets('report sheet $locale ${mode.name}', (tester) async {
      final api = FakeApi(listings: [syntheticItem(1)], details: {listingId(1): syntheticDetail(1)});
      await pumpApp(
        tester,
        api: api,
        locale: locale,
        themeMode: mode,
        size: const Size(412, 1000),
        tokenStore: MemoryTokenStore(refreshToken: 'stored'),
      );
      final l10n = await stringsFor(locale);
      await tester.tap(find.byType(Card).first);
      await tester.pumpAndSettle();
      await tester.tap(find.byTooltip(l10n.reportAction));
      await tester.pumpAndSettle();
      await tester.tap(find.text(l10n.reportReasonWrongInformation));
      await tester.pumpAndSettle();
      await expectLater(
        find.byType(MaterialApp),
        matchesGoldenFile('goldens/report_sheet_${locale.languageCode}_${mode.name}.png'),
      );
    });
  }

  testWidgets('account tab my light at double text size', (tester) async {
    await pumpApp(tester, locale: const Locale('my'), size: const Size(412, 1400), textScale: 2);
    await tester.tap(find.descendant(of: find.byType(NavigationBar), matching: find.text('အကောင့်')));
    await tester.pumpAndSettle();
    await expectLater(find.byType(MaterialApp), matchesGoldenFile('goldens/account_my_light_2x.png'));
  });

  testWidgets('account tab my light', (tester) async {
    await pumpApp(tester, locale: const Locale('my'), size: const Size(412, 900));
    await tester.tap(find.descendant(of: find.byType(NavigationBar), matching: find.text('အကောင့်')));
    await tester.pumpAndSettle();
    await expectLater(find.byType(MaterialApp), matchesGoldenFile('goldens/account_my_light.png'));
  });
}
