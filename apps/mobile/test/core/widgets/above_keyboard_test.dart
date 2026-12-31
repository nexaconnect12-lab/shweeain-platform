import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shweeain_mobile/app/app.dart';
import 'package:shweeain_mobile/app/router.dart';
import 'package:shweeain_mobile/core/routing/app_routes.dart';
import 'package:shweeain_mobile/features/messages/ui/thread_page.dart';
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

  for (final (name, size, scale, height) in [
    ('held sideways', const Size(680, 466), 1.0, 230.0),
    ('with the largest text', const Size(400, 680), 3.1, 306.0),
  ]) {
    for (final page in [AppRoutes.place, AppRoutes.searchFilters]) {
      testWidgets('$name, "Show rooms" on $page makes room while typing; dragging the page brings it back', (
        tester,
      ) async {
        await pumpApp(tester, api: FakeApi(), start: page, size: size, textScale: scale);
        final button = find.byType(ShowRoomsButton);
        expect(button, findsOneWidget);
        final field = find.byType(TextField).first;
        await tester.ensureVisible(field);
        await tester.showKeyboard(field);
        await showKeyboard(tester, height: height);
        expect(button, findsNothing);
        expect(tester.testTextInput.isVisible, isTrue);

        await tester.drag(field, const Offset(0, -60));
        await tester.pumpAndSettle();
        expect(tester.testTextInput.isVisible, isFalse);
        await showKeyboard(tester, height: 0);
        expect(button, findsOneWidget);
        expect(tester.takeException(), isNull);
      }, variant: TargetPlatformVariant.mobile());
    }
  }

  // Measured on an Android phone held sideways: the keyboard leaves room for the clock, a title and tabs, no more.
  Future<void> typeSideways(WidgetTester tester, Finder field) async {
    await tester.ensureVisible(field);
    await tester.showKeyboard(field);
    await showKeyboard(tester, height: 252);
  }

  void expectFieldInSight(WidgetTester tester, Finder field) {
    expect(tester.getRect(field).top, greaterThanOrEqualTo(52));
    expect(tester.getRect(field).bottom, lessThanOrEqualTo(411 - 252));
    expect(tester.takeException(), isNull);
  }

  for (final page in [AppRoutes.place, AppRoutes.searchFilters]) {
    testWidgets('an Android phone held sideways shows the field being typed in on $page', (tester) async {
      tester.view.padding = const FakeViewPadding(top: 52);
      addTearDown(tester.view.resetPadding);
      await pumpApp(tester, api: FakeApi(), start: page, size: const Size(923, 411));
      final title = find.byType(AppBar);
      expect(title, findsOneWidget);
      final field = find.byType(TextField).first;
      await typeSideways(tester, field);
      expect(title, findsNothing);
      expectFieldInSight(tester, field);

      await tester.enterText(field, '7');
      await showKeyboard(tester, height: 0);
      expect(title, findsOneWidget);
      expect(find.widgetWithText(TextField, '7'), findsOneWidget);
    });
  }

  testWidgets('a chat inside the tabs shows its text field on a phone held sideways', (tester) async {
    tester.view.padding = const FakeViewPadding(top: 52);
    addTearDown(tester.view.resetPadding);
    final api = filledApi();
    await pumpApp(
      tester,
      api: api,
      tokenStore: MemoryTokenStore(refreshToken: 'stored'),
      size: const Size(923, 411),
    );
    final chat = screens(api).entries.firstWhere((s) => s.value.startsWith('${AppRoutes.messages}/')).value;
    ProviderScope.containerOf(tester.element(find.byType(ShweEainApp))).read(routerProvider).go(chat);
    await tester.pumpAndSettle();
    final field = find.byType(TextField);
    await typeSideways(tester, field);
    expect(find.byType(AppBar), findsNothing);
    expectFieldInSight(tester, field);

    await tester.enterText(field, 'Is it still free?');
    await showKeyboard(tester, height: 0);
    expect(find.byType(AppBar), findsOneWidget);
    expect(find.byType(SafetyNotice), findsOneWidget);
    expect(find.widgetWithText(TextField, 'Is it still free?'), findsOneWidget);
  });

  testWidgets('another tab closes the keyboard; turning or unfolding the phone does not', (tester) async {
    await pumpApp(tester, api: FakeApi(), start: AppRoutes.place, size: const Size(466, 680));
    Future<void> type() async {
      await tester.showKeyboard(find.byType(TextField));
      await showKeyboard(tester, height: 260);
    }

    await type();
    await tester.enterText(find.byType(TextField), 'Ser');
    for (final size in [const Size(940, 660), const Size(680, 466), const Size(466, 680)]) {
      tester.view.physicalSize = size;
      await tester.pumpAndSettle();
      expect(tester.testTextInput.isVisible, isTrue, reason: '$size');
      expect(find.text('Ser'), findsOneWidget, reason: '$size');
    }

    await tester.tap(find.text('Postal code'));
    await tester.pumpAndSettle();
    expect(tester.testTextInput.isVisible, isFalse);

    await type();
    // Below the field: a finger on it moves the cursor instead.
    await tester.flingFrom(
      tester.getBottomLeft(find.byType(TabBarView)) + const Offset(60, -20),
      const Offset(300, 0),
      1000,
    );
    await tester.pumpAndSettle();
    expect(tester.testTextInput.isVisible, isFalse);
  }, variant: TargetPlatformVariant.mobile());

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
