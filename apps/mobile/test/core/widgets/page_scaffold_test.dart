import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shweeain_mobile/core/routing/app_routes.dart';
import 'package:shweeain_mobile/core/widgets/page_scaffold.dart';
import 'package:shweeain_mobile/features/search/ui/home_banner.dart';
import 'package:shweeain_mobile/features/search/ui/search_widgets.dart';

import '../../helpers/test_app.dart';

/// The outer screen of the iPhone Duo, about: its column with camera and clock is 84 wide.
const _duo = Size(466, 678);
const _column = 84.0;

void _screen(WidgetTester tester, Size size, {double left = 0, double right = 0}) {
  tester.view
    ..devicePixelRatio = 1
    ..physicalSize = size
    ..padding = FakeViewPadding(left: left, right: right)
    ..viewPadding = FakeViewPadding(left: left, right: right);
  addTearDown(tester.view.reset);
}

const _text = Key('text');
const _button = Key('button');

Widget _page() => MaterialApp(
  home: PageScaffold(
    appBar: AppBar(title: const Text('Page')),
    body: ListView(
      padding: const EdgeInsets.symmetric(horizontal: 16),
      children: const [
        SizedBox(key: _text, height: 40, child: TextField()),
        SizedBox(height: 2000),
      ],
    ),
    bottomNavigationBar: SafeArea(
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: FilledButton(key: _button, onPressed: () {}, child: const Text('Go')),
      ),
    ),
  ),
);

void main() {
  testWidgets('content and bottom button end where the column of the iPhone Duo begins', (tester) async {
    _screen(tester, _duo, right: _column);
    await tester.pumpWidget(_page());
    for (final part in [_text, _button]) {
      expect(tester.getRect(find.byKey(part)).left, 16, reason: '$part');
      expect(tester.getRect(find.byKey(part)).right, _duo.width - _column, reason: '$part');
    }
    expect(tester.getSize(find.byType(AppBar)).width, _duo.width);
  });

  testWidgets('rows of a list end at the same line', (tester) async {
    _screen(tester, _duo, right: _column);
    await tester.pumpWidget(
      MaterialApp(
        home: PageScaffold(
          body: ListView(
            children: const [
              ListTile(
                title: Text('Row'),
                trailing: SizedBox(key: _text, width: 24, height: 24),
              ),
            ],
          ),
        ),
      ),
    );
    expect(tester.getRect(find.byKey(_text)).right, lessThanOrEqualTo(_duo.width - _column));
  });

  testWidgets('without anything at the sides a page is as wide as before', (tester) async {
    _screen(tester, const Size(400, 800));
    await tester.pumpWidget(_page());
    for (final part in [_text, _button]) {
      expect(tester.getRect(find.byKey(part)).left, 16, reason: '$part');
      expect(tester.getRect(find.byKey(part)).right, 384, reason: '$part');
    }
  });

  testWidgets('what was typed stays when the phone is turned or opened', (tester) async {
    _screen(tester, _duo, right: _column);
    await tester.pumpWidget(_page());
    await tester.enterText(find.byType(TextField), 'Bugis');
    _screen(tester, const Size(900, 640));
    await tester.pump();
    expect(find.text('Bugis'), findsOneWidget);
  });

  testWidgets('home: the search bar and the rooms stay clear, the picture reaches the edge', (tester) async {
    _screen(tester, _duo, right: _column);
    await pumpApp(tester, start: AppRoutes.search, size: tester.view.physicalSize);
    expect(tester.getRect(find.byType(PlaceSearchBar)).right, lessThanOrEqualTo(_duo.width - _column));
    expect(tester.getRect(find.text('Newest rooms')).right, lessThanOrEqualTo(_duo.width - _column));
    expect(tester.getSize(find.byType(HomeBanner)).width, _duo.width);
  });

  group('the tabs', () {
    Future<double> endOfLastTab(WidgetTester tester) async {
      await pumpApp(tester, start: AppRoutes.search, size: tester.view.physicalSize);
      return tester.getRect(find.byType(NavigationDestination).last).right;
    }

    testWidgets('use the whole width of an iPhone Duo held upright', (tester) async {
      _screen(tester, _duo, right: _column);
      expect(await endOfLastTab(tester), _duo.width);
    }, variant: TargetPlatformVariant.only(TargetPlatform.iOS));

    testWidgets('keep clear of the camera when it is held sideways', (tester) async {
      _screen(tester, _duo.flipped, right: _column);
      expect(await endOfLastTab(tester), _duo.height - _column);
    }, variant: TargetPlatformVariant.only(TargetPlatform.iOS));

    testWidgets('keep clear of both sides of an iPhone with a notch', (tester) async {
      _screen(tester, const Size(874, 402), left: 62, right: 62);
      expect(await endOfLastTab(tester), 874 - 62);
    }, variant: TargetPlatformVariant.only(TargetPlatform.iOS));

    testWidgets('stay as they are on Android', (tester) async {
      _screen(tester, _duo, right: _column);
      expect(await endOfLastTab(tester), _duo.width - _column);
    }, variant: TargetPlatformVariant.only(TargetPlatform.android));
  });

  test('every page uses PageScaffold, except those that keep clear of the sides themselves', () {
    const own = {'page_scaffold.dart', 'photo_viewer.dart', 'app_shell.dart', 'update_views.dart', 'home_page.dart'};
    final plain = RegExp(r'(?<![\w.])Scaffold\(');
    final forgotten = [
      for (final file in Directory('lib').listSync(recursive: true).whereType<File>())
        if (file.path.endsWith('.dart') &&
            !own.contains(file.uri.pathSegments.last) &&
            plain.hasMatch(file.readAsStringSync()))
          file.path,
    ];
    expect(forgotten, isEmpty);
  });
}
