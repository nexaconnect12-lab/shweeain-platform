import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shweeain_mobile/app/app.dart';
import 'package:shweeain_mobile/app/router.dart';
import 'package:shweeain_mobile/core/routing/app_routes.dart';
import 'package:shweeain_mobile/features/search/ui/filters_page.dart';

import '../../accessibility/screens.dart';
import '../../helpers/fake_api.dart';
import '../../helpers/fake_auth.dart';
import '../../helpers/test_app.dart';

/// The buttons at the bottom of a page stay in reach while the keyboard is open.
void main() {
  const keyboard = 336.0;
  const top = 800 - keyboard;

  Future<void> showKeyboard(WidgetTester tester, {double height = keyboard}) async {
    tester.view.viewInsets = FakeViewPadding(bottom: height);
    await tester.pumpAndSettle();
  }

  for (final page in [AppRoutes.place, AppRoutes.searchFilters]) {
    testWidgets('"Show rooms" on $page moves up with the keyboard and back', (tester) async {
      await pumpApp(tester, api: FakeApi(), start: page);
      final button = find.byType(ShowRoomsButton);
      final before = tester.getRect(button);
      await showKeyboard(tester);
      expect(tester.getRect(button).bottom, lessThanOrEqualTo(top));
      expect(tester.getRect(button).bottom, greaterThan(top - 40));
      expect(tester.getSize(button), before.size);
      await showKeyboard(tester, height: 0);
      expect(tester.getRect(button), before);
    }, variant: TargetPlatformVariant.mobile());
  }

  for (final page in [AppRoutes.place, AppRoutes.searchFilters]) {
    testWidgets('$page fits on a small phone with double text and the keyboard', (tester) async {
      await pumpApp(tester, api: FakeApi(), start: page, size: const Size(320, 640), textScale: 2);
      await showKeyboard(tester, height: 260);
      expect(tester.takeException(), isNull);
      expect(tester.getRect(find.byType(ShowRoomsButton)).bottom, lessThanOrEqualTo(640 - 260));
    });
  }

  for (final (name, action) in [('wizard location', 'Next'), ('edit ad', null)]) {
    testWidgets('$name: the frame of the tabs already keeps the buttons in reach', (tester) async {
      final api = filledApi();
      await pumpApp(
        tester,
        api: api,
        tokenStore: MemoryTokenStore(refreshToken: 'stored'),
      );
      ProviderScope.containerOf(tester.element(find.byType(ShweEainApp))).read(routerProvider).go(screens(api)[name]!);
      await tester.pumpAndSettle();
      await showKeyboard(tester);
      final button = action == null ? find.byType(FilledButton).last : find.widgetWithText(FilledButton, action);
      expect(tester.getRect(button).bottom, lessThanOrEqualTo(top));
    });
  }
}
